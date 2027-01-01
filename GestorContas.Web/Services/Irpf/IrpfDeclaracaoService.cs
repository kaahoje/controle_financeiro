using GestorContas.Web.Data;
using GestorContas.Web.Models;
using GestorContas.Web.Models.Enums;
using GestorContas.Web.Models.Patrimonio;
using GestorContas.Web.Models.ViewModels;
using GestorContas.Web.Services.Mei;
using Microsoft.EntityFrameworkCore;

namespace GestorContas.Web.Services.Irpf
{
    public class IrpfDeclaracaoService : IIrpfDeclaracaoService
    {
        private readonly AppDbContext _context;
        private readonly IMeiObrigacoesService _meiService;

        private const decimal DeducaoPorDependenteAnual = 2275.08m;
        private const decimal TetoEducacaoAnualPorPessoa = 3561.50m;
        private const decimal TetoDescontoSimplificado = 16754.34m;

        public IrpfDeclaracaoService(AppDbContext context, IMeiObrigacoesService meiService)
        {
            _context = context;
            _meiService = meiService;
        }

        public async Task<IrpfDeclaracaoViewModel> ConstruirDeclaracaoAsync(int? anoCalendario)
        {
            var contas = await _context.Contas.AsNoTracking().OrderBy(c => c.Nome).ToListAsync();
            var lancamentos = await _context.Lancamentos
                .AsNoTracking()
                .Include(l => l.Categoria)
                .Include(l => l.Conta)
                .ToListAsync();
            var snapshots = await _context.SaldosFechamentoAnualContas.AsNoTracking().ToListAsync();
            var bens = await _context.BensDireitosPatrimoniais.AsNoTracking().ToListAsync();
            var relatoriosMei = await _context.MeiRelatoriosMensais.AsNoTracking().ToListAsync();
            var declaracoesMei = await _context.MeiDeclaracoesAnuais.AsNoTracking().ToListAsync();

            var anosSet = new HashSet<int> { 2024, 2025, 2026, DateTime.Today.Year };
            foreach (var l in lancamentos)
                if (l.Data.Year >= 2024) anosSet.Add(l.Data.Year);
            foreach (var r in relatoriosMei)
                if (r.Ano >= 2024) anosSet.Add(r.Ano);
            foreach (var d in declaracoesMei)
                if (d.AnoCalendario >= 2024) anosSet.Add(d.AnoCalendario);

            var anosDisponiveis = anosSet.OrderByDescending(x => x).ToList();

            int anoAlvo = anoCalendario.HasValue && anosDisponiveis.Contains(anoCalendario.Value)
                ? anoCalendario.Value
                : (anosDisponiveis.Contains(DateTime.Today.Year - 1) ? DateTime.Today.Year - 1 : anosDisponiveis.First());

            var configAnual = await _context.IrpfConfiguracoesAnuais
                .AsNoTracking()
                .FirstOrDefaultAsync(c => c.AnoCalendario == anoAlvo)
                ?? new IrpfConfiguracaoAnual { AnoCalendario = anoAlvo, QuantidadeDependentes = 0 };

            var informes = await _context.IrpfInformesRendimentosAnuais
                .AsNoTracking()
                .Where(i => i.AnoCalendario == anoAlvo)
                .OrderBy(i => i.NomeFontePagadora)
                .ToListAsync();

            // 1. Dados do MEI -> IRPF (via IMeiObrigacoesService)
            var resumoMei = await _meiService.ObterResumoAnualAsync(anoAlvo);
            decimal parcelaIsentaMei = resumoMei.ParcelaIsentaIrpf;
            decimal parcelaTributavelMei = resumoMei.ParcelaTributavelIrpf;

            // 2. Lançamentos PF do ano-calendário
            var lancsAnoPf = lancamentos
                .Where(l => l.Data.Year == anoAlvo
                    && l.Conta != null && l.Conta.Titularidade == TitularidadeConta.PessoaFisica
                    && l.Categoria != null && !l.Categoria.ParaTransferencia
                    && !l.EhReembolsoTerceiros
                    && l.Categoria.TipoFluxo != TipoFluxoCategoria.ReembolsoOuRepasseTerceiros)
                .OrderByDescending(l => l.Data)
                .ToList();

            var lancamentosSalarioPf = lancsAnoPf
                .Where(l => l.Tipo == TipoLancamento.Entrada
                    && l.Conta!.ConsiderarNoDiagnostico
                    && l.Categoria!.NaturezaFiscalIrpf == NaturezaFiscalIrpfCategoria.RendimentoTributavelTrabalhoPf)
                .Select(MapItem)
                .ToList();

            decimal totalSalariosExtratoPf = Math.Round(lancamentosSalarioPf.Sum(x => x.Valor), 2);
            bool usandoEstimativaExtratoPf = !informes.Any();

            decimal rendTribInformes = Math.Round(informes.Sum(i => i.RendimentosTributaveisBrutos), 2);
            decimal previdenciaOficial = Math.Round(informes.Sum(i => i.PrevidenciaOficial), 2);
            decimal irrfRetido = Math.Round(informes.Sum(i => i.IrrfRetido), 2);
            decimal decimoTerceiro = Math.Round(informes.Sum(i => i.DecimoTerceiroLiquido), 2);
            decimal isentosInformes = Math.Round(informes.Sum(i => i.RendimentosIsentos), 2);

            decimal baseSalariosParaSimulacao = usandoEstimativaExtratoPf
                ? totalSalariosExtratoPf
                : rendTribInformes;

            decimal totalRendTribConsiderados = Math.Round(baseSalariosParaSimulacao + parcelaTributavelMei, 2);

            decimal outrosIsentosPf = Math.Round(lancsAnoPf
                .Where(l => l.Tipo == TipoLancamento.Entrada
                    && l.Conta!.ConsiderarNoDiagnostico
                    && l.Categoria!.NaturezaFiscalIrpf == NaturezaFiscalIrpfCategoria.RendimentoIsentoPf)
                .Sum(l => l.Valor), 2);

            decimal totalRendIsentos = Math.Round(parcelaIsentaMei + outrosIsentosPf + isentosInformes, 2);

            decimal rendAplicacoesExtrato = Math.Round(lancsAnoPf
                .Where(l => l.Tipo == TipoLancamento.Entrada
                    && l.Conta!.ConsiderarNoDiagnostico
                    && l.Categoria!.NaturezaFiscalIrpf == NaturezaFiscalIrpfCategoria.RendimentoTributacaoExclusivaInvestimento)
                .Sum(l => l.Valor), 2);

            // 3. Pagamentos Efetuados (Saúde & Educação) com triagem DedutivelIrpfConfirmado
            var lancamentosSaude = lancsAnoPf
                .Where(l => l.Tipo == TipoLancamento.Saida
                    && l.Categoria!.NaturezaFiscalIrpf == NaturezaFiscalIrpfCategoria.DespesaMedicaOdontologica)
                .Select(MapItem)
                .ToList();

            decimal saudeBruto = Math.Round(lancamentosSaude.Sum(x => x.Valor), 2);
            decimal saudeDedutivel = Math.Round(lancamentosSaude.Where(x => x.DedutivelIrpfConfirmado).Sum(x => x.Valor), 2);

            var lancamentosEducacao = lancsAnoPf
                .Where(l => l.Tipo == TipoLancamento.Saida
                    && l.Categoria!.NaturezaFiscalIrpf == NaturezaFiscalIrpfCategoria.DespesaInstrucaoEducacao)
                .Select(MapItem)
                .ToList();

            decimal educacaoBruto = Math.Round(lancamentosEducacao.Sum(x => x.Valor), 2);
            decimal educacaoValidadoBruto = Math.Round(lancamentosEducacao.Where(x => x.DedutivelIrpfConfirmado).Sum(x => x.Valor), 2);
            decimal tetoEducacaoTotal = TetoEducacaoAnualPorPessoa * (1 + Math.Max(0, configAnual.QuantidadeDependentes));
            decimal educacaoDedutivelAplicado = Math.Round(Math.Min(educacaoValidadoBruto, tetoEducacaoTotal), 2);

            // 4. Saldos em 31/12/(ano-1) e 31/12/ano para Bens e Direitos + Dívidas
            var snapshotsLookup = snapshots.ToDictionary(s => (s.ContaId, s.Ano));

            decimal ObterSaldoEm31Dez(Conta c, int ano)
            {
                if (snapshotsLookup.TryGetValue((c.Id, ano), out var snap))
                    return Math.Round(snap.SaldoEm31Dez, 2);

                var corte = new DateTime(ano, 12, 31);
                var mov = lancamentos
                    .Where(l => l.ContaId == c.Id && l.Data.Date <= corte)
                    .Sum(l => l.Tipo == TipoLancamento.Entrada ? l.Valor : -l.Valor);

                return Math.Round(c.SaldoInicial + mov, 2);
            }

            var bensEDireitos = new List<FichaBemDireitoIrpfDto>();
            var dividasEOnus = new List<FichaDividaIrpfDto>();
            decimal saldoContasPj = 0m;

            foreach (var c in contas)
            {
                decimal sAnt = ObterSaldoEm31Dez(c, anoAlvo - 1);
                decimal sAtu = ObterSaldoEm31Dez(c, anoAlvo);

                if (c.Titularidade == TitularidadeConta.PessoaJuridica)
                {
                    saldoContasPj += sAtu;
                    continue;
                }

                // Contas de Passivo / Empréstimo vão para Dívidas e Ônus Reais
                if (c.ClassePatrimonial == ClassePatrimonialConta.PassivoCredito)
                {
                    decimal divAnt = sAnt < 0 ? Math.Abs(sAnt) : 0m;
                    decimal divAtu = sAtu < 0 ? Math.Abs(sAtu) : 0m;

                    if (divAnt > 0 || divAtu > 0)
                    {
                        decimal pagoNoAno = lancamentos
                            .Where(l => l.ContaId == c.Id && l.Data.Year == anoAlvo && l.Tipo == TipoLancamento.Entrada)
                            .Sum(l => l.Valor);

                        dividasEOnus.Add(new FichaDividaIrpfDto
                        {
                            Codigo = c.ConsiderarNoDiagnostico ? "16" : "13",
                            Titulo = c.Nome,
                            DiscriminacaoSugerida = $"{c.Nome}{(string.IsNullOrWhiteSpace(c.Descricao) ? "" : $" - {c.Descricao}")}. Saldo devedor em 31/12/{anoAlvo}: {divAtu:C2}.",
                            SaldoAnterior = Math.Round(divAnt, 2),
                            SaldoAtual = Math.Round(divAtu, 2),
                            ValorPagoNoAno = Math.Round(pagoNoAno, 2),
                            ObrigatorioAcima5Mil = divAtu > 5000m || divAnt > 5000m
                        });
                    }
                    continue;
                }

                // Contas isoladas de ressarcimento (não-passivo) não entram como bem próprio
                if (!c.ConsiderarNoDiagnostico)
                    continue;

                var (grupoCod, grupoNome) = c.ClassePatrimonial switch
                {
                    ClassePatrimonialConta.LiquidezOperacional => ("06 - 01", "Depósito à Vista e Numerário (Conta Corrente)"),
                    ClassePatrimonialConta.RendaFixaReserva => ("04 - 02", "Aplicações e Investimentos (CDB / RDB / Tesouro)"),
                    ClassePatrimonialConta.RendaVariavelCripto => ("03 / 08", "Ações / Renda Variável / Criptoativos"),
                    _ => ("99 - 99", "Outros Bens e Direitos")
                };

                decimal valAntPos = Math.Max(0m, sAnt);
                decimal valAtuPos = Math.Max(0m, sAtu);

                bensEDireitos.Add(new FichaBemDireitoIrpfDto
                {
                    GrupoCodigo = grupoCod,
                    GrupoNome = grupoNome,
                    Titulo = c.Nome,
                    DiscriminacaoSugerida = $"Saldo mantido em {c.Nome}{(string.IsNullOrWhiteSpace(c.Descricao) ? "" : $" ({c.Descricao})")} em 31/12/{anoAlvo}.",
                    SaldoAnterior = valAntPos,
                    SaldoAtual = valAtuPos,
                    DispensadoMenor140 = valAntPos < 140m && valAtuPos < 140m
                });
            }

            // Bens físicos / imobilizados PF cadastrados no Balanço
            foreach (var b in bens.Where(x => x.Titularidade == TitularidadeConta.PessoaFisica
                && x.AnoAquisicao <= anoAlvo
                && (!x.AnoBaixa.HasValue || x.AnoBaixa.Value >= anoAlvo)))
            {
                decimal valAnt = b.AnoAquisicao <= (anoAlvo - 1) ? b.ValorCustoIrpf : 0m;
                decimal valAtu = b.ValorCustoIrpf;

                bensEDireitos.Add(new FichaBemDireitoIrpfDto
                {
                    GrupoCodigo = $"{(int)b.GrupoIrpf:00} - {b.CodigoIrpf}",
                    GrupoNome = b.GrupoIrpf.ToString(),
                    Titulo = b.Descricao,
                    DiscriminacaoSugerida = string.IsNullOrWhiteSpace(b.DiscriminacaoIrpf)
                        ? $"{b.Descricao} adquirido em {b.AnoAquisicao} pelo custo de {b.ValorCustoIrpf:C2}."
                        : b.DiscriminacaoIrpf,
                    SaldoAnterior = Math.Round(valAnt, 2),
                    SaldoAtual = Math.Round(valAtu, 2),
                    DispensadoMenor140 = false
                });
            }

            // 5. Simulador Comparativo (Completa vs. Simplificada)
            decimal deducaoDependentes = Math.Round(configAnual.QuantidadeDependentes * DeducaoPorDependenteAnual, 2);
            decimal totalDeducoesLegais = Math.Round(previdenciaOficial + deducaoDependentes + saudeDedutivel + educacaoDedutivelAplicado, 2);
            decimal baseCompleta = Math.Max(0m, Math.Round(totalRendTribConsiderados - totalDeducoesLegais, 2));
            decimal impBrutoCompleta = CalcularImpostoAnualTabelaProgressiva(baseCompleta);
            decimal saldoImpCompleta = Math.Round(impBrutoCompleta - irrfRetido, 2);

            decimal descontoSimplificado = Math.Round(Math.Min(totalRendTribConsiderados * 0.20m, TetoDescontoSimplificado), 2);
            decimal baseSimplificada = Math.Max(0m, Math.Round(totalRendTribConsiderados - descontoSimplificado, 2));
            decimal impBrutoSimplificada = CalcularImpostoAnualTabelaProgressiva(baseSimplificada);
            decimal saldoImpSimplificada = Math.Round(impBrutoSimplificada - irrfRetido, 2);

            string modeloRec = saldoImpCompleta < saldoImpSimplificada ? "Completa (Deduções Legais)" : "Simplificada (20%)";
            decimal economiaModelo = Math.Round(Math.Abs(saldoImpCompleta - saldoImpSimplificada), 2);

            // 6. Alertas inteligentes de obrigatoriedade & consistência
            var alertas = new List<string>();
            if (usandoEstimativaExtratoPf && totalSalariosExtratoPf > 0)
                alertas.Add($"Sem Informe de Rendimentos cadastrado para {anoAlvo}: a simulação está usando os recebimentos líquidos do extrato PF ({totalSalariosExtratoPf:C2}). Cadastre o Informe para considerar salário bruto, INSS e IRRF retido na fonte.");
            if (resumoMei.TotalConsolidadoTeto > 0 && !resumoMei.DeclaracaoAnual?.Transmitida == true)
                alertas.Add($"Faturamento MEI apurado em {anoAlvo} ({resumoMei.TotalConsolidadoTeto:C2}), mas a DASN-SIMEI ainda não consta como transmitida.");
            if (saudeBruto > 0 && saudeDedutivel == 0)
                alertas.Add($"Existem {lancamentosSaude.Count} lançamentos na categoria Saúde ({saudeBruto:C2}) sem triagem de comprovante fiscal. Marque apenas consultas/exames com recibo/CPF (despesas de farmácia sem internação não são dedutíveis).");
            if (dividasEOnus.Any(d => d.ObrigatorioAcima5Mil))
                alertas.Add("Há dívidas/empréstimos acima de R$ 5.000,00 em 31/12 — preenchimento obrigatório na ficha 'Dívidas e Ônus Reais'.");

            return new IrpfDeclaracaoViewModel
            {
                AnoCalendario = anoAlvo,
                AnosDisponiveis = anosDisponiveis,
                ConfigAnual = configAnual,
                CnpjMei = resumoMei.Configuracao.Cnpj,
                RazaoSocialMei = resumoMei.Configuracao.RazaoSocial,
                ReceitaBrutaMei = resumoMei.TotalConsolidadoTeto,
                DespesasComprovadasMei = resumoMei.TotalDespesasAno,
                LucroLiquidoMei = resumoMei.LucroLiquidoContabil,
                ParcelaIsentaMeiCod13 = parcelaIsentaMei,
                ParcelaTributavelMei = parcelaTributavelMei,
                DasnTransmitida = resumoMei.DeclaracaoAnual?.Transmitida ?? false,
                ReciboDasn = resumoMei.DeclaracaoAnual?.NumeroRecibo,
                InformesCadastrados = informes,
                TotalSalariosLiquidosExtratoPf = totalSalariosExtratoPf,
                LancamentosSalarioPf = lancamentosSalarioPf,
                UsandoEstimativaExtratoPf = usandoEstimativaExtratoPf,
                TotalRendimentosTributaveisConsiderados = totalRendTribConsiderados,
                TotalPrevidenciaOficial = previdenciaOficial,
                TotalIrrfRetido = irrfRetido,
                OutrosIsentosExtratoPf = outrosIsentosPf,
                TotalIsentosInformes = isentosInformes,
                TotalRendimentosIsentos = totalRendIsentos,
                TotalDecimoTerceiro = decimoTerceiro,
                TotalRendimentosAplicacoesExtrato = rendAplicacoesExtrato,
                LancamentosSaude = lancamentosSaude,
                TotalSaudeBrutoCategoria = saudeBruto,
                TotalSaudeValidadoDedutivel = saudeDedutivel,
                LancamentosEducacao = lancamentosEducacao,
                TotalEducacaoBrutoCategoria = educacaoBruto,
                TotalEducacaoValidadoBruto = educacaoValidadoBruto,
                TetoAnualEducacaoPorPessoa = TetoEducacaoAnualPorPessoa,
                TotalEducacaoDedutivelAplicado = educacaoDedutivelAplicado,
                BensEDireitos = bensEDireitos,
                TotalBensAnterior = Math.Round(bensEDireitos.Sum(b => b.SaldoAnterior), 2),
                TotalBensAtual = Math.Round(bensEDireitos.Sum(b => b.SaldoAtual), 2),
                SaldoInformativoContasPj = Math.Round(saldoContasPj, 2),
                DividasEOnus = dividasEOnus,
                TotalDividasAnterior = Math.Round(dividasEOnus.Sum(d => d.SaldoAnterior), 2),
                TotalDividasAtual = Math.Round(dividasEOnus.Sum(d => d.SaldoAtual), 2),
                DeducaoDependentes = deducaoDependentes,
                TotalDeducoesLegais = totalDeducoesLegais,
                BaseCalculoCompleta = baseCompleta,
                ImpostoBrutoCompleta = impBrutoCompleta,
                SaldoImpostoCompleta = saldoImpCompleta,
                DescontoSimplificado20 = descontoSimplificado,
                BaseCalculoSimplificada = baseSimplificada,
                ImpostoBrutoSimplificada = impBrutoSimplificada,
                SaldoImpostoSimplificada = saldoImpSimplificada,
                ModeloRecomendado = modeloRec,
                EconomiaModeloRecomendado = economiaModelo,
                AlertasObrigatoriedadeEConsistencia = alertas
            };
        }

        public async Task SalvarConfigAnualAsync(int anoCalendario, int quantidadeDependentes, string? observacoes)
        {
            var cfg = await _context.IrpfConfiguracoesAnuais
                .FirstOrDefaultAsync(c => c.AnoCalendario == anoCalendario);

            if (cfg == null)
            {
                _context.IrpfConfiguracoesAnuais.Add(new IrpfConfiguracaoAnual
                {
                    AnoCalendario = anoCalendario,
                    QuantidadeDependentes = Math.Max(0, quantidadeDependentes),
                    Observacoes = observacoes,
                    DataAtualizacao = DateTime.UtcNow
                });
            }
            else
            {
                cfg.QuantidadeDependentes = Math.Max(0, quantidadeDependentes);
                cfg.Observacoes = observacoes;
                cfg.DataAtualizacao = DateTime.UtcNow;
            }

            await _context.SaveChangesAsync();
        }

        public async Task SalvarInformeAsync(IrpfInformeRendimentoAnual informe)
        {
            if (informe.Id == 0)
            {
                informe.DataAtualizacao = DateTime.UtcNow;
                _context.IrpfInformesRendimentosAnuais.Add(informe);
            }
            else
            {
                var existente = await _context.IrpfInformesRendimentosAnuais.FindAsync(informe.Id);
                if (existente == null)
                {
                    informe.Id = 0;
                    informe.DataAtualizacao = DateTime.UtcNow;
                    _context.IrpfInformesRendimentosAnuais.Add(informe);
                }
                else
                {
                    existente.AnoCalendario = informe.AnoCalendario;
                    existente.NomeFontePagadora = informe.NomeFontePagadora;
                    existente.CnpjFontePagadora = informe.CnpjFontePagadora;
                    existente.RendimentosTributaveisBrutos = informe.RendimentosTributaveisBrutos;
                    existente.PrevidenciaOficial = informe.PrevidenciaOficial;
                    existente.IrrfRetido = informe.IrrfRetido;
                    existente.DecimoTerceiroLiquido = informe.DecimoTerceiroLiquido;
                    existente.RendimentosIsentos = informe.RendimentosIsentos;
                    existente.DataAtualizacao = DateTime.UtcNow;
                }
            }

            await _context.SaveChangesAsync();
        }

        public async Task ExcluirInformeAsync(int id)
        {
            var item = await _context.IrpfInformesRendimentosAnuais.FindAsync(id);
            if (item == null) return;
            _context.IrpfInformesRendimentosAnuais.Remove(item);
            await _context.SaveChangesAsync();
        }

        public async Task AlternarComprovanteLancamentoAsync(int lancamentoId)
        {
            var l = await _context.Lancamentos.FindAsync(lancamentoId);
            if (l == null) return;
            l.DedutivelIrpfConfirmado = !l.DedutivelIrpfConfirmado;
            await _context.SaveChangesAsync();
        }

        public async Task DefinirComprovanteEmLoteAsync(int anoCalendario, NaturezaFiscalIrpfCategoria natureza, bool confirmado)
        {
            var itens = await _context.Lancamentos
                .Include(l => l.Categoria)
                .Include(l => l.Conta)
                .Where(l => l.Data.Year == anoCalendario
                    && l.Tipo == TipoLancamento.Saida
                    && l.Conta != null && l.Conta.Titularidade == TitularidadeConta.PessoaFisica
                    && l.Categoria != null && l.Categoria.NaturezaFiscalIrpf == natureza)
                .ToListAsync();

            foreach (var item in itens)
                item.DedutivelIrpfConfirmado = confirmado;

            await _context.SaveChangesAsync();
        }

        private static LancamentoIrpfItemDto MapItem(Lancamento l) => new()
        {
            LancamentoId = l.Id,
            Data = l.Data,
            Descricao = l.Descricao,
            ContaNome = l.Conta?.Nome ?? "-",
            CategoriaNome = l.Categoria?.Nome ?? "-",
            Valor = l.Valor,
            DedutivelIrpfConfirmado = l.DedutivelIrpfConfirmado,
            NaturezaFiscal = l.Categoria?.NaturezaFiscalIrpf ?? NaturezaFiscalIrpfCategoria.NaoAplicavel
        };

        private static decimal CalcularImpostoAnualTabelaProgressiva(decimal baseCalculo)
        {
            if (baseCalculo <= 28467.20m) return 0m;
            if (baseCalculo <= 33919.80m) return Math.Max(0m, Math.Round(baseCalculo * 0.075m - 2135.04m, 2));
            if (baseCalculo <= 45012.60m) return Math.Max(0m, Math.Round(baseCalculo * 0.150m - 4679.03m, 2));
            if (baseCalculo <= 55976.16m) return Math.Max(0m, Math.Round(baseCalculo * 0.225m - 8054.97m, 2));
            return Math.Max(0m, Math.Round(baseCalculo * 0.275m - 10853.78m, 2));
        }
    }
}
