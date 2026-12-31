using System.Globalization;
using System.Text;
using GestorContas.Web.Data;
using GestorContas.Web.Models;
using GestorContas.Web.Models.Enums;
using GestorContas.Web.Models.Mei;
using GestorContas.Web.Models.ViewModels;
using GestorContas.Web.Services.Conciliacao;
using Microsoft.EntityFrameworkCore;

namespace GestorContas.Web.Services.Dashboard
{
    public class DashboardFinanceiroService : IDashboardFinanceiroService
    {
        private readonly AppDbContext _context;
        private readonly Mei.IMeiObrigacoesService _meiObrigacoesService;
        private static readonly CultureInfo PtBr = new("pt-BR");

        public DashboardFinanceiroService(AppDbContext context, Mei.IMeiObrigacoesService meiObrigacoesService)
        {
            _context = context;
            _meiObrigacoesService = meiObrigacoesService;
        }

        public async Task<DashboardViewModel> ConstruirDashboardAsync(int mes, int ano)
        {
            var mesRef = Math.Clamp(mes, 1, 12);
            var anoRef = Math.Clamp(ano, 2000, 2100);
            var inicioMes = new DateTime(anoRef, mesRef, 1);
            var fimMes = inicioMes.AddMonths(1).AddDays(-1);
            var inicioMesAnterior = inicioMes.AddMonths(-1);
            var fimMesAnterior = inicioMes.AddDays(-1);

            // Materialização em memória (EF Core SQLite não suporta Sum em decimal via SQL)
            var contas = await _context.Contas
                .AsNoTracking()
                .Where(c => c.Ativa)
                .OrderBy(c => c.Nome)
                .ToListAsync();

            var categorias = await _context.Categorias
                .AsNoTracking()
                .ToListAsync();

            var lancamentos = await _context.Lancamentos
                .AsNoTracking()
                .Include(l => l.Categoria)
                .Include(l => l.Conta)
                .ToListAsync();

            var prefeituras = await _context.Prefeituras
                .AsNoTracking()
                .Include(p => p.Cliente)
                .ToListAsync();

            var meiConfig = await _context.MeiConfiguracoes
                .AsNoTracking()
                .FirstOrDefaultAsync();

            var meiRelatoriosAno = await _context.MeiRelatoriosMensais
                .AsNoTracking()
                .Where(r => r.Ano == anoRef)
                .ToListAsync();

            var dataCompDasMesRef = new DateTime(anoRef, mesRef, 1).AddMonths(-1);
            await _meiObrigacoesService.SincronizarDasComExtratoPjAsync(anoRef);
            if (dataCompDasMesRef.Year != anoRef)
                await _meiObrigacoesService.SincronizarDasComExtratoPjAsync(dataCompDasMesRef.Year);

            var meiDasRelevantes = await _context.MeiDasMensais
                .AsNoTracking()
                .Where(d => d.AnoCompetencia == anoRef
                            || (d.AnoCompetencia == dataCompDasMesRef.Year && d.MesCompetencia == dataCompDasMesRef.Month))
                .ToListAsync();

            var certidoesMei = await _context.MeiCertidoesRegularidade
                .AsNoTracking()
                .ToListAsync();

            var categoriasPorId = categorias.ToDictionary(c => c.Id);
            var contasPorId = contas.ToDictionary(c => c.Id);
            var lancamentosPorConta = lancamentos
                .GroupBy(l => l.ContaId)
                .ToDictionary(g => g.Key, g => g.ToList());

            var anosDisponiveis = lancamentos
                .Select(l => l.Data.Year)
                .Append(DateTime.Today.Year)
                .Append(anoRef)
                .Distinct()
                .OrderByDescending(y => y)
                .ToList();

            var dashboard = new DashboardViewModel
            {
                MesSelecionado = mesRef,
                AnoSelecionado = anoRef,
                PeriodoFormatado = PtBr.TextInfo.ToTitleCase(inicioMes.ToString("MMMM 'de' yyyy", PtBr)),
                AnosDisponiveis = anosDisponiveis,
                ResumoMensal = new ResumoMensalViewModel
                {
                    MesAno = inicioMes
                }
            };

            // 1. Balanço Patrimonial & Classificação das Contas na data de corte do período selecionado
            // (Para o mês atual ou futuro usamos todos os saldos até o fim do mês selecionado; na prática até fimMes)
            var saldosContasFimMes = new List<ContaSaldoViewModel>();
            foreach (var conta in contas)
            {
                lancamentosPorConta.TryGetValue(conta.Id, out var lctsConta);
                lctsConta ??= new List<Lancamento>();

                var saldoAteFimMes = CalcularSaldoContaAte(conta, lctsConta, fimMes);
                var (classe, icone, badge) = ObterApresentacaoConta(conta, saldoAteFimMes);

                saldosContasFimMes.Add(new ContaSaldoViewModel
                {
                    Id = conta.Id,
                    Nome = conta.Nome,
                    Descricao = conta.Descricao,
                    Ativa = conta.Ativa,
                    ConsiderarNoDiagnostico = conta.ConsiderarNoDiagnostico,
                    DiasToleranciaExtrato = conta.DiasToleranciaExtrato,
                    ClassePatrimonialTipo = conta.ClassePatrimonial,
                    Titularidade = conta.Titularidade,
                    Saldo = saldoAteFimMes,
                    ClassePatrimonial = classe,
                    IconeCss = icone,
                    BadgeCss = badge
                });
            }

            var contasProprias = saldosContasFimMes.Where(c => c.ConsiderarNoDiagnostico).ToList();
            var ativosRendaFixa = contasProprias.Where(c => c.ClassePatrimonialTipo == ClassePatrimonialConta.RendaFixaReserva && c.Saldo > 0).Sum(c => c.Saldo);
            var ativosRendaVariavel = contasProprias.Where(c => c.ClassePatrimonialTipo == ClassePatrimonialConta.RendaVariavelCripto && c.Saldo > 0).Sum(c => c.Saldo);
            var ativosLiquidez = contasProprias.Where(c => (c.ClassePatrimonialTipo == ClassePatrimonialConta.LiquidezOperacional || c.ClassePatrimonialTipo == ClassePatrimonialConta.PassivoCredito) && c.Saldo > 0).Sum(c => c.Saldo);
            var ativosTotais = ativosLiquidez + ativosRendaFixa + ativosRendaVariavel;
            var passivosTotais = contasProprias.Where(c => c.Saldo < 0).Sum(c => Math.Abs(c.Saldo));
            var patrimonioLiquidoFimMes = ativosTotais - passivosTotais;
            static bool EhContaEmprestimoIsolada(ContaSaldoViewModel c) =>
                !c.ConsiderarNoDiagnostico && c.ClassePatrimonialTipo == ClassePatrimonialConta.PassivoCredito;

            var custodiaTerceiros = saldosContasFimMes
                .Where(c => !c.ConsiderarNoDiagnostico && !EhContaEmprestimoIsolada(c))
                .Sum(c => c.Saldo);

            foreach (var c in saldosContasFimMes)
            {
                if (!c.ConsiderarNoDiagnostico || ativosTotais <= 0 || c.Saldo <= 0)
                    c.ParticipacaoPercentual = 0m;
                else
                    c.ParticipacaoPercentual = Math.Round((c.Saldo / ativosTotais) * 100m, 1);
            }

            dashboard.Contas = saldosContasFimMes
                .Where(c => !EhContaEmprestimoIsolada(c) && (c.ConsiderarNoDiagnostico || c.Saldo != 0m))
                .OrderByDescending(c => c.ConsiderarNoDiagnostico)
                .ThenByDescending(c => Math.Abs(c.Saldo))
                .ToList();

            var patrimonioLiquidoMesAnterior = CalcularPatrimonioLiquidoNaData(contas, lancamentosPorConta, fimMesAnterior);
            var patrimonioLiquido6MAtras = CalcularPatrimonioLiquidoNaData(contas, lancamentosPorConta, inicioMes.AddMonths(-6).AddDays(-1));

            dashboard.Patrimonio = new PatrimonioExecutivoViewModel
            {
                AtivosLiquidezImediata = ativosLiquidez,
                AtivosRendaFixa = ativosRendaFixa,
                AtivosRendaVariavel = ativosRendaVariavel,
                AtivosTotais = ativosTotais,
                PassivosExigibilidades = passivosTotais,
                PatrimonioLiquido = patrimonioLiquidoFimMes,
                SaldoCustodiaTerceiros = custodiaTerceiros,
                VariacaoPatrimonioMoMPercentual = CalcularVariacaoPercentual(patrimonioLiquidoFimMes, patrimonioLiquidoMesAnterior),
                VariacaoPatrimonio6MPercentual = CalcularVariacaoPercentual(patrimonioLiquidoFimMes, patrimonioLiquido6MAtras),
                IndiceLiquidezPercentual = ativosTotais > 0
                    ? Math.Round(((ativosLiquidez + ativosRendaFixa) / ativosTotais) * 100m, 1)
                    : 0m,
                IndiceSolvencia = passivosTotais > 0
                    ? Math.Round(ativosTotais / passivosTotais, 2)
                    : null
            };

            // 2. Fluxo de Caixa Operacional (excluindo contas de terceiros, transferências internas e reembolsos neutros; estornos abatem a despesa)
            bool EhLancamentoProprio(Lancamento l) =>
                contasPorId.TryGetValue(l.ContaId, out var ct) && ct.ConsiderarNoDiagnostico;

            Categoria? ObterCategoria(Lancamento l) =>
                l.Categoria ?? (categoriasPorId.TryGetValue(l.CategoriaId, out var c) ? c : null);

            bool EhTransferencia(Lancamento l) =>
                ObterCategoria(l)?.ParaTransferencia == true;

            bool EhFluxoEmprestimoIsolado(Lancamento l) =>
                !EhTransferencia(l) &&
                ObterCategoria(l)?.TipoFluxo == TipoFluxoCategoria.EmprestimoOuAmortizacao;

            bool EhFluxoNeutroTerceiros(Lancamento l) =>
                !EhTransferencia(l) && !EhFluxoEmprestimoIsolado(l) &&
                (l.EhReembolsoTerceiros || ObterCategoria(l)?.TipoFluxo == TipoFluxoCategoria.ReembolsoOuRepasseTerceiros);

            bool EhReceitaPropria(Lancamento l) =>
                !EhTransferencia(l) && !EhFluxoEmprestimoIsolado(l) && !EhFluxoNeutroTerceiros(l) &&
                l.Tipo == TipoLancamento.Entrada &&
                ObterCategoria(l)?.TipoFluxo == TipoFluxoCategoria.ReceitaOperacional;

            bool EhEstornoDespesa(Lancamento l) =>
                !EhTransferencia(l) && !EhFluxoEmprestimoIsolado(l) && !EhFluxoNeutroTerceiros(l) &&
                l.Tipo == TipoLancamento.Entrada &&
                (ObterCategoria(l)?.TipoFluxo ?? TipoFluxoCategoria.DespesaOperacional) == TipoFluxoCategoria.DespesaOperacional;

            bool EhDespesaBrutaPropria(Lancamento l) =>
                !EhTransferencia(l) && !EhFluxoEmprestimoIsolado(l) && !EhFluxoNeutroTerceiros(l) &&
                l.Tipo == TipoLancamento.Saida;

            (decimal EntradasProprias,
             decimal SaidasLiquidas,
             decimal SaidasCustoVidaPf,
             decimal SaidasOperacionaisPj,
             decimal SaidasRepassesTerceiros,
             decimal FluxoEmprestimos,
             decimal EstornosAbatidos,
             decimal ReembolsosLiquidos,
             List<(int CategoriaId, string Nome, decimal Liquido, decimal Bruto, decimal Abatimento, int QuantidadeSaidas)> CategoriasLiquidas)
            ConsolidarPeriodoOperacional(DateTime ini, DateTime fim)
            {
                var movs = lancamentos
                    .Where(l => l.Data >= ini && l.Data <= fim && EhLancamentoProprio(l))
                    .ToList();

                var entProprias = movs.Where(EhReceitaPropria).Sum(l => l.Valor);

                var catGrupos = movs
                    .Where(l => EhDespesaBrutaPropria(l) || EhEstornoDespesa(l))
                    .GroupBy(l => new
                    {
                        l.CategoriaId,
                        Nome = ObterCategoria(l)?.Nome ?? "Sem Categoria"
                    })
                    .Select(g =>
                    {
                        var bruto = g.Where(x => x.Tipo == TipoLancamento.Saida).Sum(x => x.Valor);
                        var estornos = g.Where(x => x.Tipo == TipoLancamento.Entrada).Sum(x => x.Valor);
                        var abatimento = Math.Min(bruto, estornos);
                        var liquido = bruto - abatimento;
                        var excedente = estornos - abatimento;
                        var qtdSaidas = g.Count(x => x.Tipo == TipoLancamento.Saida);
                        return (g.Key.CategoriaId, g.Key.Nome, Liquido: liquido, Bruto: bruto, Abatimento: abatimento, Excedente: excedente, QuantidadeSaidas: qtdSaidas);
                    })
                    .ToList();

                var saiLiquidas = catGrupos.Sum(c => c.Liquido);
                var saiCustoVidaPf = movs
                    .Where(l => (EhDespesaBrutaPropria(l) || EhEstornoDespesa(l))
                                && contasPorId.TryGetValue(l.ContaId, out var ctPf)
                                && ctPf.Titularidade == TitularidadeConta.PessoaFisica)
                    .GroupBy(l => l.CategoriaId)
                    .Sum(g =>
                    {
                        var b = g.Where(x => x.Tipo == TipoLancamento.Saida).Sum(x => x.Valor);
                        var e = g.Where(x => x.Tipo == TipoLancamento.Entrada).Sum(x => x.Valor);
                        return b - Math.Min(b, e);
                    });
                var saiOperacionaisPj = Math.Max(0m, saiLiquidas - saiCustoVidaPf);
                var saiRepassesTerceiros = movs
                    .Where(l => EhFluxoNeutroTerceiros(l) && l.Tipo == TipoLancamento.Saida)
                    .Sum(l => l.Valor);
                var fluxoEmprestimos = movs
                    .Where(EhFluxoEmprestimoIsolado)
                    .Sum(l => l.Tipo == TipoLancamento.Entrada ? l.Valor : -l.Valor);

                var estAbatidos = catGrupos.Sum(c => c.Abatimento);
                var reembLiquidos = movs
                    .Where(EhFluxoNeutroTerceiros)
                    .Sum(l => l.Tipo == TipoLancamento.Entrada ? l.Valor : -l.Valor)
                    + catGrupos.Sum(c => c.Excedente);

                var lista = catGrupos
                    .Select(c => (c.CategoriaId, c.Nome, c.Liquido, c.Bruto, c.Abatimento, c.QuantidadeSaidas))
                    .ToList();

                return (entProprias, saiLiquidas, saiCustoVidaPf, saiOperacionaisPj, saiRepassesTerceiros, fluxoEmprestimos, estAbatidos, reembLiquidos, lista);
            }

            var lancamentosPropriosMes = lancamentos
                .Where(l => l.Data >= inicioMes && l.Data <= fimMes && EhLancamentoProprio(l))
                .ToList();

            var consolidadoMes = ConsolidarPeriodoOperacional(inicioMes, fimMes);
            var entradasMes = consolidadoMes.EntradasProprias;
            var saidasMes = consolidadoMes.SaidasLiquidas;
            var fluxoLivreMes = entradasMes - saidasMes;

            dashboard.ResumoMensal.TotalEntradas = entradasMes;
            dashboard.ResumoMensal.TotalSaidas = saidasMes;

            var consolidadoMesAnt = ConsolidarPeriodoOperacional(inicioMesAnterior, fimMesAnterior);
            var entradasMesAnt = consolidadoMesAnt.EntradasProprias;
            var saidasMesAnt = consolidadoMesAnt.SaidasLiquidas;

            // Aportes brutos, resgates e aportes líquidos para contas de investimento (Renda Fixa / Variável) no mês
            bool EhContaInvestimento(int contaId) =>
                contasPorId.TryGetValue(contaId, out var ct) &&
                (ct.ClassePatrimonial == ClassePatrimonialConta.RendaFixaReserva ||
                 ct.ClassePatrimonial == ClassePatrimonialConta.RendaVariavelCripto);

            var aportesInvestimentoMes = lancamentosPropriosMes
                .Where(l => l.Tipo == TipoLancamento.Entrada && EhTransferencia(l) && EhContaInvestimento(l.ContaId))
                .Sum(l => l.Valor);

            var resgatesInvestimentoMes = lancamentosPropriosMes
                .Where(l => l.Tipo == TipoLancamento.Saida && EhTransferencia(l) && EhContaInvestimento(l.ContaId))
                .Sum(l => l.Valor);

            var aportesInvestimentoLiquidoMes = aportesInvestimentoMes - resgatesInvestimentoMes;

            var todasTransferenciasProprias = lancamentos
                .Where(l => EhLancamentoProprio(l) && EhTransferencia(l))
                .ToList();
            var conciliacaoTransferencias = ConciliadorTransferenciasHelper.Conciliar(todasTransferenciasProprias, contasPorId);

            var transfMes = lancamentosPropriosMes.Where(EhTransferencia).ToList();
            var transfEntradasMes = transfMes.Where(l => l.Tipo == TipoLancamento.Entrada).Sum(l => l.Valor);
            var transfSaidasMes = transfMes.Where(l => l.Tipo == TipoLancamento.Saida).Sum(l => l.Valor);
            var desbalancoBrutoCalendarioMes = transfEntradasMes - transfSaidasMes;
            var desbalancoTransfMes = transfMes
                .Where(l => !conciliacaoTransferencias.IdsConciliados.Contains(l.Id))
                .Sum(l => l.Tipo == TipoLancamento.Entrada ? l.Valor : -l.Valor);

            var paresToleranciaMes = conciliacaoTransferencias.ParesConciliados
                .Where(p => p.DiferencaDias > 0 &&
                    ((p.Saida.Data >= inicioMes && p.Saida.Data <= fimMes) ||
                     (p.Entrada.Data >= inicioMes && p.Entrada.Data <= fimMes)))
                .ToList();

            var viradasMesConciliadas = paresToleranciaMes
                .Where(p => p.CruzouViradaMes)
                .Select(p => $"{p.Saida.Valor:C}: saída {p.ContaSaidaNome} ({p.Saida.Data:dd/MM}) ↔ entrada {p.ContaEntradaNome} ({p.Entrada.Data:dd/MM}) • defasagem de {p.DiferencaDias}d coberta pela regra de até {p.ToleranciaPermitidaDias}d em {p.ContaRegraNome}")
                .ToList();

            // 3. Série Histórica de 12 meses (para gráficos, Burn Rate 6M, Volatilidade e HHI de receitas)
            var serie12Meses = new List<(DateTime Inicio, decimal Entradas, decimal Saidas, decimal SaidasPf, decimal SaidasPj, decimal RepassesSaida, decimal Patrimonio)>();
            for (int i = 11; i >= 0; i--)
            {
                var ini = inicioMes.AddMonths(-i);
                var fim = ini.AddMonths(1).AddDays(-1);
                var cons = ConsolidarPeriodoOperacional(ini, fim);
                var pl = CalcularPatrimonioLiquidoNaData(contas, lancamentosPorConta, fim);
                serie12Meses.Add((ini, cons.EntradasProprias, cons.SaidasLiquidas, cons.SaidasCustoVidaPf, cons.SaidasOperacionaisPj, cons.SaidasRepassesTerceiros, pl));
            }

            // Janela de 6 meses encerrada no mês selecionado (apenas meses com movimentação; se nenhum, usa o mês atual)
            var janela6M = serie12Meses.Skip(6).ToList();
            var mesesComMovimento6M = janela6M.Where(m => m.Entradas > 0 || m.Saidas > 0).ToList();
            if (!mesesComMovimento6M.Any())
                mesesComMovimento6M = janela6M;

            var receitaMedia6M = mesesComMovimento6M.Average(m => m.Entradas);
            var burnRate6M = mesesComMovimento6M.Average(m => m.SaidasPf);
            if (burnRate6M <= 0m)
                burnRate6M = mesesComMovimento6M.Average(m => m.Saidas);
            var burnRatePj6M = mesesComMovimento6M.Average(m => m.SaidasPj);
            var burnRateRepasses6M = mesesComMovimento6M.Average(m => m.RepassesSaida);
            var desvioReceitas6M = CalcularDesvioPadrao(mesesComMovimento6M.Select(m => m.Entradas).ToList());
            var desvioDespesas6M = CalcularDesvioPadrao(mesesComMovimento6M.Select(m => m.Saidas).ToList());

            var taxaPoupanca = entradasMes > 0
                ? Math.Round((fluxoLivreMes / entradasMes) * 100m, 1)
                : 0m;
            var valorMeta20 = Math.Round(entradasMes * 0.20m, 2);
            var liquidezDisponivelFimMes = ativosLiquidez + ativosRendaFixa;
            var runwayMeses = burnRate6M > 0 && liquidezDisponivelFimMes > 0
                ? Math.Round(liquidezDisponivelFimMes / burnRate6M, 1)
                : 0m;
            var runwayPlMeses = burnRate6M > 0 && patrimonioLiquidoFimMes > 0
                ? Math.Round(patrimonioLiquidoFimMes / burnRate6M, 1)
                : 0m;

            dashboard.Eficiencia = new EficienciaFluxoCaixaViewModel
            {
                EntradasOperacionais = entradasMes,
                SaidasOperacionais = saidasMes,
                FluxoCaixaLivre = fluxoLivreMes,
                TotalEstornosAbatidosMes = consolidadoMes.EstornosAbatidos,
                SaldoReembolsosTerceirosMes = consolidadoMes.ReembolsosLiquidos,
                SaldoFluxoEmprestimosMes = consolidadoMes.FluxoEmprestimos,
                VariacaoEntradasMoMPercentual = CalcularVariacaoPercentual(entradasMes, entradasMesAnt),
                VariacaoSaidasMoMPercentual = CalcularVariacaoPercentual(saidasMes, saidasMesAnt),
                TaxaPoupancaPercentual = taxaPoupanca,
                MetaPoupancaPercentual = 20m,
                ValorMetaPoupanca = valorMeta20,
                DiferencaParaMeta = fluxoLivreMes - valorMeta20,
                AportesInvestimentoBrutoMes = aportesInvestimentoMes,
                ResgatesInvestimentoMes = resgatesInvestimentoMes,
                AportesInvestimentoLiquidoMes = aportesInvestimentoLiquidoMes,
                TaxaAporteInvestimentoPercentual = entradasMes > 0
                    ? Math.Round((aportesInvestimentoLiquidoMes / entradasMes) * 100m, 1)
                    : 0m,
                IndiceCoberturaOperacional = saidasMes > 0
                    ? Math.Round(entradasMes / saidasMes, 2)
                    : (entradasMes > 0 ? 9.99m : 0m),
                ReceitaMedia6Meses = Math.Round(receitaMedia6M, 2),
                BurnRateMedio6Meses = Math.Round(burnRate6M, 2),
                BurnRatePjMedio6Meses = Math.Round(burnRatePj6M, 2),
                BurnRateRepassesTerceiros6Meses = Math.Round(burnRateRepasses6M, 2),
                LiquidezDisponivelReserva = liquidezDisponivelFimMes,
                RunwayMeses = runwayMeses,
                RunwayPatrimonioLiquidoMeses = runwayPlMeses,
                ClassificacaoRunway = runwayMeses >= 12m ? "Fortaleza (12m+)" :
                                      runwayMeses >= 6m ? "Sólida (6m–12m)" :
                                      runwayMeses >= 3m ? "Moderada (3m–6m)" :
                                      "Vulnerável (< 3m)"
            };

            // 4. Despesas por Categoria, Regra 50/30/20, Pareto 80/20, HHI e Z-Score
            var inicioJanela6MAnt = inicioMes.AddMonths(-6);
            var fimJanela6MAnt = inicioMes.AddDays(-1);
            var movsDespesa6MAnteriores = lancamentos
                .Where(l => l.Data >= inicioJanela6MAnt && l.Data <= fimJanela6MAnt
                            && EhLancamentoProprio(l)
                            && (EhDespesaBrutaPropria(l) || EhEstornoDespesa(l)))
                .ToList();

            var gruposMes = consolidadoMes.CategoriasLiquidas
                .Where(c => c.Liquido > 0)
                .OrderByDescending(c => c.Liquido)
                .ToList();

            var listaCategorias = new List<CategoriaResumoViewModel>();
            decimal acumuladoPareto = 0m;
            bool pareto80Cruzado = false;
            decimal somaQuadradosHhiDespesas = 0m;
            decimal totalEssenciais = 0m;
            decimal totalFlexiveis = 0m;

            foreach (var item in gruposMes)
            {
                var pct = saidasMes > 0 ? (item.Liquido / saidasMes) * 100m : 0m;
                acumuladoPareto += pct;
                somaQuadradosHhiDespesas += pct * pct;

                var isPareto80 = !pareto80Cruzado;
                if (acumuladoPareto >= 80m)
                    pareto80Cruzado = true;

                var naturezaEnum = categoriasPorId.TryGetValue(item.CategoriaId, out var catRef)
                    ? catRef.NaturezaOrcamentaria
                    : NaturezaOrcamentariaCategoria.Flexivel;

                if (naturezaEnum == NaturezaOrcamentariaCategoria.Essencial)
                    totalEssenciais += item.Liquido;
                else
                    totalFlexiveis += item.Liquido;

                // Série histórica de 6 meses anteriores desta categoria (líquida de estornos)
                var totaisMensaisCat = new List<decimal>();
                for (int m = 6; m >= 1; m--)
                {
                    var iniM = inicioMes.AddMonths(-m);
                    var fimM = iniM.AddMonths(1).AddDays(-1);
                    var movsCatM = movsDespesa6MAnteriores
                        .Where(l => l.CategoriaId == item.CategoriaId && l.Data >= iniM && l.Data <= fimM)
                        .ToList();
                    var brutoM = movsCatM.Where(l => l.Tipo == TipoLancamento.Saida).Sum(l => l.Valor);
                    var estornoM = movsCatM.Where(l => l.Tipo == TipoLancamento.Entrada).Sum(l => l.Valor);
                    totaisMensaisCat.Add(Math.Max(0m, brutoM - estornoM));
                }

                var mesesComGastoCat = totaisMensaisCat.Where(v => v > 0).ToList();
                var media6MCat = mesesComGastoCat.Any() ? totaisMensaisCat.Average() : 0m;
                var sigmaCat = CalcularDesvioPadrao(totaisMensaisCat);
                var zScore = sigmaCat > 0 ? Math.Round((item.Liquido - media6MCat) / sigmaCat, 2) : 0m;
                var variacaoVsMedia = media6MCat > 0 ? Math.Round(((item.Liquido - media6MCat) / media6MCat) * 100m, 1) : 0m;
                var isAnomalia = item.Liquido >= 100m && media6MCat > 0m && (zScore >= 1.25m || variacaoVsMedia >= 35m);

                listaCategorias.Add(new CategoriaResumoViewModel
                {
                    CategoriaId = item.CategoriaId,
                    CategoriaNome = item.Nome,
                    Total = item.Liquido,
                    TotalBruto = item.Bruto,
                    TotalEstornos = item.Abatimento,
                    QuantidadeLancamentos = item.QuantidadeSaidas,
                    PercentualDoTotal = Math.Round(pct, 1),
                    PercentualAcumuladoPareto = Math.Min(100m, Math.Round(acumuladoPareto, 1)),
                    Media6Meses = Math.Round(media6MCat, 2),
                    VariacaoVsMediaPercentual = variacaoVsMedia,
                    ZScore = zScore,
                    Natureza = naturezaEnum,
                    NaturezaOrcamentaria = naturezaEnum == NaturezaOrcamentariaCategoria.Essencial ? "Essencial" : "Flexível",
                    IsNucleoPareto80 = isPareto80,
                    IsAnomaliaEstatistica = isAnomalia
                });
            }

            dashboard.DespesasPorCategoria = listaCategorias;

            dashboard.Orcamento = new AlocacaoOrcamentariaViewModel
            {
                DespesasEssenciais = totalEssenciais,
                DespesasFlexiveis = totalFlexiveis,
                PesoEssenciaisSobreRendaPercentual = entradasMes > 0 ? Math.Round((totalEssenciais / entradasMes) * 100m, 1) : 0m,
                PesoFlexiveisSobreRendaPercentual = entradasMes > 0 ? Math.Round((totalFlexiveis / entradasMes) * 100m, 1) : 0m,
                GrauRigidezOrcamentariaPercentual = saidasMes > 0 ? Math.Round((totalEssenciais / saidasMes) * 100m, 1) : 0m
            };

            // HHI de Receitas (últimos 6 meses por categoria de entrada própria)
            var inicio6MIncluso = inicioMes.AddMonths(-5);
            var entradas6MCat = lancamentos
                .Where(l => l.Data >= inicio6MIncluso && l.Data <= fimMes
                            && EhLancamentoProprio(l) && EhReceitaPropria(l))
                .GroupBy(l => l.CategoriaId)
                .Select(g => g.Sum(x => x.Valor))
                .ToList();
            var somaEntradas6M = entradas6MCat.Sum();
            var hhiReceitas = somaEntradas6M > 0
                ? (int)Math.Round(entradas6MCat.Sum(v => { var p = (v / somaEntradas6M) * 100m; return p * p; }))
                : 0;

            var hhiDespesasInt = (int)Math.Round(somaQuadradosHhiDespesas);

            dashboard.Risco = new RiscoConcentracaoViewModel
            {
                HhiDespesas = hhiDespesasInt,
                NivelConcentracaoDespesas = ClassificarHhi(hhiDespesasInt),
                HhiReceitas6M = hhiReceitas,
                NivelConcentracaoReceitas = ClassificarHhi(hhiReceitas),
                CategoriasPareto80Count = listaCategorias.Count(c => c.IsNucleoPareto80),
                TotalCategoriasComGasto = listaCategorias.Count,
                DesvioPadraoReceitas6M = Math.Round(desvioReceitas6M, 2),
                CvReceitas6MPercentual = receitaMedia6M > 0 ? Math.Round((desvioReceitas6M / receitaMedia6M) * 100m, 1) : 0m,
                DesvioPadraoDespesas6M = Math.Round(desvioDespesas6M, 2),
                CvDespesas6MPercentual = burnRate6M > 0 ? Math.Round((desvioDespesas6M / burnRate6M) * 100m, 1) : 0m,
                AnomaliasDetectadasCount = listaCategorias.Count(c => c.IsAnomaliaEstatistica),
                DesbalancoTransferenciasMes = desbalancoTransfMes,
                DesbalancoBrutoCalendarioMes = desbalancoBrutoCalendarioMes,
                ParesConciliadosToleranciaMesCount = paresToleranciaMes.Count,
                TransferenciasViradaMesConciliadas = viradasMesConciliadas
            };

            // 5. Governança Corporativa PJ / MEI & Recebíveis de Prefeituras
            var limiteMei = meiConfig?.LimiteAnualFaturamento > 0 ? meiConfig.LimiteAnualFaturamento : 81000m;
            decimal faturamentoMeiAno = 0m;
            int mesesComFaturamentoMei = 0;

            for (int m = 1; m <= 12; m++)
            {
                var relMes = meiRelatoriosAno.FirstOrDefault(r => r.Mes == m)?.TotalGeral ?? 0m;
                var prefMes = prefeituras
                    .Where(Mei.MeiObrigacoesService.EhFaturamentoMeiCliente)
                    .Where(p =>
                    {
                        var dtRef = Mei.MeiObrigacoesService.ObterDataCompetenciaMei(p);
                        return dtRef.HasValue && dtRef.Value.Year == anoRef && dtRef.Value.Month == m;
                    })
                    .Sum(p => p.Valor ?? 0m);

                var fatMes = Math.Max(relMes, prefMes);
                if (fatMes > 0)
                {
                    faturamentoMeiAno += fatMes;
                    mesesComFaturamentoMei++;
                }
            }

            var hoje = DateTime.Today;
            var recebiveisEmAberto = prefeituras
                .Where(p => p.Entrada && !p.RecebidoEfetivamente)
                .ToList();

            var recebiveisVencidos = recebiveisEmAberto
                .Where(p => (p.VencimentoDaParcela ?? p.Data)?.Date < hoje)
                .ToList();

            var recebiveisProx30 = recebiveisEmAberto
                .Where(p =>
                {
                    var v = (p.VencimentoDaParcela ?? p.Data)?.Date;
                    return v.HasValue && v.Value >= hoje && v.Value <= hoje.AddDays(30);
                })
                .ToList();

            var nfPendentes = prefeituras
                .Where(p => Mei.MeiObrigacoesService.EhFaturamentoMeiCliente(p)
                            && Mei.MeiObrigacoesService.ObterDataCompetenciaMei(p)?.Year == anoRef
                            && !p.NotaFiscalEmitida
                            && string.IsNullOrWhiteSpace(p.ArquivoNotaFiscal))
                .Count();

            var dasMesRef = meiDasRelevantes.FirstOrDefault(d => d.AnoCompetencia == dataCompDasMesRef.Year && d.MesCompetencia == dataCompDasMesRef.Month);
            var vencDasMesRef = new DateTime(anoRef, mesRef, 20);
            var dasPagoNoMes = dasMesRef?.Pago ?? false;
            var dasAVencerNoMes = !dasPagoNoMes && (dasMesRef?.DataVencimento.Date ?? vencDasMesRef) > hoje;
            var dasPendentesAno = meiDasRelevantes.Count(d => d.AnoCompetencia == anoRef && !d.Pago && d.DataVencimento.Date <= hoje);
            var certidoesAlerta = certidoesMei.Count(c =>
                (c.DataValidade.HasValue && c.DataValidade.Value.Date <= hoje.AddDays(15))
                || (c.MonitorarValidade && !c.DataValidade.HasValue));

            var projecaoRunRateMei = mesesComFaturamentoMei > 0
                ? Math.Round((faturamentoMeiAno / mesesComFaturamentoMei) * 12m, 2)
                : 0m;

            dashboard.GovernancaPj = new GovernancaPjMeiViewModel
            {
                LimiteAnualMei = limiteMei,
                FaturamentoAcumuladoAno = faturamentoMeiAno,
                PercentualTetoMei = limiteMei > 0 ? Math.Round((faturamentoMeiAno / limiteMei) * 100m, 1) : 0m,
                ProjecaoAnualRunRate = projecaoRunRateMei,
                MargemDisponivelTeto = Math.Max(0m, limiteMei - faturamentoMeiAno),
                RecebiveisAbertosTotal = recebiveisEmAberto.Sum(p => p.Valor ?? 0m),
                RecebiveisVencidosTotal = recebiveisVencidos.Sum(p => p.Valor ?? 0m),
                RecebiveisVencidosCount = recebiveisVencidos.Count,
                RecebiveisProximos30DiasTotal = recebiveisProx30.Sum(p => p.Valor ?? 0m),
                NotasFiscaisPendentesCount = nfPendentes,
                DasCompetenciaPago = dasPagoNoMes,
                DasCompetenciaAVencer = dasAVencerNoMes,
                DasPendentesAnoCount = dasPendentesAno,
                CertidoesAlertaCount = certidoesAlerta
            };

            // 5b. Apuração Isolada — Empréstimos & Amortizações (separada do Patrimônio Principal)
            var contasEmprestimoIsoladas = saldosContasFimMes
                .Where(EhContaEmprestimoIsolada)
                .ToList();
            var contasEmprestimoIds = contasEmprestimoIsoladas
                .Select(c => c.Id)
                .ToHashSet();

            var movsControleEmp = lancamentos
                .Where(l => contasEmprestimoIds.Contains(l.ContaId) && l.Data <= fimMes)
                .OrderByDescending(l => l.Data)
                .ThenByDescending(l => l.Id)
                .ToList();

            var movsCaixaProprioEmp = lancamentos
                .Where(l => EhLancamentoProprio(l) && EhFluxoEmprestimoIsolado(l) && l.Data <= fimMes)
                .OrderByDescending(l => l.Data)
                .ThenByDescending(l => l.Id)
                .ToList();

            // Pareamento 1-para-1 entre amortizações pagas no caixa próprio e baixas registradas na conta de controle
            var entradasControleDisponiveis = movsControleEmp
                .Where(l => l.Tipo == TipoLancamento.Entrada)
                .ToList();
            var entradasControlePareadas = new HashSet<int>();
            var amortizacoesSemBaixaIds = new HashSet<int>();

            foreach (var saidaCaixa in movsCaixaProprioEmp.Where(l => l.Tipo == TipoLancamento.Saida))
            {
                var baixa = entradasControleDisponiveis.FirstOrDefault(e =>
                    !entradasControlePareadas.Contains(e.Id)
                    && e.Valor == saidaCaixa.Valor
                    && Math.Abs((saidaCaixa.Data.Date - e.Data.Date).TotalDays) <= 3);

                if (baixa != null)
                    entradasControlePareadas.Add(baixa.Id);
                else
                    amortizacoesSemBaixaIds.Add(saidaCaixa.Id);
            }

            var saldoInicialControleEmp = contas
                .Where(c => contasEmprestimoIds.Contains(c.Id))
                .Sum(c => c.SaldoInicial);
            var totalTomadoEmp = movsControleEmp.Where(l => l.Tipo == TipoLancamento.Saida).Sum(l => l.Valor);
            var totalBaixadoEmp = movsControleEmp.Where(l => l.Tipo == TipoLancamento.Entrada).Sum(l => l.Valor);
            var saldoControleEmp = saldoInicialControleEmp + totalBaixadoEmp - totalTomadoEmp;

            var amortSemBaixaValor = movsCaixaProprioEmp
                .Where(l => amortizacoesSemBaixaIds.Contains(l.Id))
                .Sum(l => l.Valor);
            var saldoResidualEstimadoEmp = saldoControleEmp < 0m
                ? Math.Min(0m, saldoControleEmp + amortSemBaixaValor)
                : saldoControleEmp;

            dashboard.ApuracaoEmprestimos = new ApuracaoEmprestimosIsoladaViewModel
            {
                PossuiDados = contasEmprestimoIds.Any() || movsCaixaProprioEmp.Any(),
                TotalTomadoContaControle = totalTomadoEmp,
                TotalBaixadoContaControle = totalBaixadoEmp,
                SaldoContaControle = saldoControleEmp,
                EntradasEmprestimoCaixaProprioAno = movsCaixaProprioEmp
                    .Where(l => l.Data.Year == anoRef && l.Tipo == TipoLancamento.Entrada)
                    .Sum(l => l.Valor),
                AmortizacoesPagasCaixaProprioAno = movsCaixaProprioEmp
                    .Where(l => l.Data.Year == anoRef && l.Tipo == TipoLancamento.Saida)
                    .Sum(l => l.Valor),
                AmortizacoesPagasCaixaProprioMes = movsCaixaProprioEmp
                    .Where(l => l.Data >= inicioMes && l.Data <= fimMes && l.Tipo == TipoLancamento.Saida)
                    .Sum(l => l.Valor),
                AmortizacoesSemBaixaNaContaControle = amortSemBaixaValor,
                AmortizacoesSemBaixaCount = amortizacoesSemBaixaIds.Count,
                SaldoResidualEstimado = saldoResidualEstimadoEmp,
                PatrimonioProprioIsolado = patrimonioLiquidoFimMes,
                PosicaoConsolidadaContabil = patrimonioLiquidoFimMes + saldoControleEmp,
                PosicaoConsolidadaEstimada = patrimonioLiquidoFimMes + saldoResidualEstimadoEmp,
                ContasIsoladasEmprestimo = contasEmprestimoIsoladas,
                MovimentosContaControle = movsControleEmp.Select(l => new MovimentoEmprestimoIsoladoViewModel
                {
                    Id = l.Id,
                    Data = l.Data,
                    Descricao = l.Descricao,
                    ContaNome = l.Conta?.Nome ?? "Empréstimo",
                    CategoriaNome = ObterCategoria(l)?.Nome ?? "Sem Categoria",
                    EhEntrada = l.Tipo == TipoLancamento.Entrada,
                    Valor = l.Valor
                }).ToList(),
                MovimentosCaixaProprio = movsCaixaProprioEmp.Select(l => new MovimentoEmprestimoIsoladoViewModel
                {
                    Id = l.Id,
                    Data = l.Data,
                    Descricao = l.Descricao,
                    ContaNome = l.Conta?.Nome ?? "Conta",
                    CategoriaNome = ObterCategoria(l)?.Nome ?? "Sem Categoria",
                    EhEntrada = l.Tipo == TipoLancamento.Entrada,
                    Valor = l.Valor,
                    SemBaixaPareadaNaContaControle = amortizacoesSemBaixaIds.Contains(l.Id)
                }).ToList()
            };

            // 6. Score Multicritério de Saúde Financeira (0-100) + Radar + Insights Acionáveis
            dashboard.Score = CalcularScoreEInsights(dashboard);

            // 7. Montar Payloads de Gráficos (legados e novos do Cockpit)
            dashboard.GraficoFluxoCaixa = new GraficoViewModel
            {
                Titulo = "Fluxo de Caixa Operacional",
                Labels = new List<string> { "Entradas", "Saídas" },
                Valores = new List<decimal> { entradasMes, saidasMes },
                Cores = new List<string> { "#10B981", "#EF4444" }
            };

            var topPareto = listaCategorias.Take(8).ToList();
            dashboard.GraficoDespesas = new GraficoViewModel
            {
                Titulo = "Curva ABC de Pareto — Despesas",
                Labels = topPareto.Select(x => x.CategoriaNome).ToList(),
                Valores = topPareto.Select(x => x.Total).ToList(),
                Cores = topPareto.Select(x => x.IsNucleoPareto80 ? "#0F172A" : "#94A3B8").ToList()
            };

            // Evolução 6 meses por conta
            var evolucaoLabels = serie12Meses.Skip(6).Select(m => m.Inicio.ToString("MMM/yy", PtBr)).ToList();
            var paletaContas = new[] { "#2563EB", "#10B981", "#F59E0B", "#8B5CF6", "#EC4899", "#06B6D4", "#EF4444", "#475569" };
            var datasetsContas = new List<DatasetViewModel>();
            int corIdx = 0;

            foreach (var contaVm in contasProprias)
            {
                if (!contasPorId.TryGetValue(contaVm.Id, out var contaEntity)) continue;
                lancamentosPorConta.TryGetValue(contaVm.Id, out var lctsConta);
                lctsConta ??= new List<Lancamento>();

                var pontos = new List<decimal>();
                foreach (var m in serie12Meses.Skip(6))
                {
                    var fimM = m.Inicio.AddMonths(1).AddDays(-1);
                    pontos.Add(CalcularSaldoContaAte(contaEntity, lctsConta, fimM));
                }

                var cor = paletaContas[corIdx % paletaContas.Length];
                corIdx++;
                datasetsContas.Add(new DatasetViewModel
                {
                    Label = contaVm.Nome,
                    Data = pontos,
                    BorderColor = cor,
                    BackgroundColor = cor,
                    Fill = false,
                    Tension = 0.35
                });
            }

            dashboard.GraficoEvolucaoSaldo = new GraficoViewModel
            {
                Titulo = "Evolução por Conta (6 Meses)",
                Labels = evolucaoLabels,
                Datasets = datasetsContas
            };

            var alocLabels = new List<string>();
            var alocValores = new List<decimal>();
            var alocCores = new List<string>();

            if (ativosLiquidez > 0) { alocLabels.Add("Liquidez Operacional"); alocValores.Add(ativosLiquidez); alocCores.Add("#2563EB"); }
            if (ativosRendaFixa > 0) { alocLabels.Add("Renda Fixa & Reserva"); alocValores.Add(ativosRendaFixa); alocCores.Add("#10B981"); }
            if (ativosRendaVariavel > 0) { alocLabels.Add("Renda Variável & Cripto"); alocValores.Add(ativosRendaVariavel); alocCores.Add("#8B5CF6"); }

            dashboard.ChartsPayload = new DashboardChartsPayloadViewModel
            {
                HistoricoLabels = serie12Meses.Select(m => m.Inicio.ToString("MMM/yy", PtBr)).ToList(),
                HistoricoEntradas = serie12Meses.Select(m => m.Entradas).ToList(),
                HistoricoSaidas = serie12Meses.Select(m => m.Saidas).ToList(),
                HistoricoFluxoLivre = serie12Meses.Select(m => m.Entradas - m.Saidas).ToList(),
                HistoricoPatrimonioLiquido = serie12Meses.Select(m => m.Patrimonio).ToList(),
                HistoricoTaxaPoupanca = serie12Meses.Select(m => m.Entradas > 0 ? Math.Round(((m.Entradas - m.Saidas) / m.Entradas) * 100m, 1) : 0m).ToList(),

                ParetoLabels = topPareto.Select(x => x.CategoriaNome).ToList(),
                ParetoValores = topPareto.Select(x => x.Total).ToList(),
                ParetoAcumuladoPercentual = topPareto.Select(x => x.PercentualAcumuladoPareto).ToList(),
                ParetoCores = topPareto.Select(x => x.IsAnomaliaEstatistica ? "#EF4444" : (x.IsNucleoPareto80 ? "#1D4ED8" : "#94A3B8")).ToList(),

                AlocacaoLabels = alocLabels,
                AlocacaoValores = alocValores,
                AlocacaoCores = alocCores,

                RadarLabels = new List<string> { "Poupança (20%)", "Autonomia (Runway)", "Equilíbrio 50/30/20", "Estabilidade", "Solvência & Fiscal" },
                RadarValores = new List<decimal>
                {
                    dashboard.Score.EixoPoupanca,
                    dashboard.Score.EixoLiquidezRunway,
                    dashboard.Score.EixoRigidez503020,
                    dashboard.Score.EixoEstabilidadeRisco,
                    dashboard.Score.EixoSolvenciaCompliance
                },

                EvolucaoContasLabels = evolucaoLabels,
                EvolucaoContasDatasets = datasetsContas
            };

            return dashboard;
        }

        private static decimal CalcularSaldoContaAte(Conta conta, List<Lancamento> lancamentos, DateTime dataLimite)
        {
            var limite = dataLimite.Date.AddDays(1).AddTicks(-1);
            var ent = lancamentos.Where(l => l.Data <= limite && l.Tipo == TipoLancamento.Entrada).Sum(l => l.Valor);
            var sai = lancamentos.Where(l => l.Data <= limite && l.Tipo == TipoLancamento.Saida).Sum(l => l.Valor);
            return conta.SaldoInicial + ent - sai;
        }

        private static decimal CalcularPatrimonioLiquidoNaData(
            List<Conta> contas,
            Dictionary<int, List<Lancamento>> lancamentosPorConta,
            DateTime dataLimite)
        {
            decimal total = 0m;
            foreach (var conta in contas.Where(c => c.ConsiderarNoDiagnostico))
            {
                lancamentosPorConta.TryGetValue(conta.Id, out var lcts);
                total += CalcularSaldoContaAte(conta, lcts ?? new List<Lancamento>(), dataLimite);
            }
            return total;
        }

        private static (string Rotulo, string Icone, string Badge) ObterApresentacaoConta(Conta conta, decimal saldoAtual)
        {
            if (!conta.ConsiderarNoDiagnostico)
                return ("Custódia / Terceiros", "bi-people-fill", "cf-badge-slate");

            if (conta.ClassePatrimonial == ClassePatrimonialConta.PassivoCredito || saldoAtual < 0)
                return ("Passivo / Crédito", "bi-exclamation-diamond-fill", "cf-badge-red");

            return conta.ClassePatrimonial switch
            {
                ClassePatrimonialConta.RendaVariavelCripto => ("Renda Variável & Cripto", "bi-currency-bitcoin", "cf-badge-purple"),
                ClassePatrimonialConta.RendaFixaReserva => ("Renda Fixa & Reserva", "bi-safe2-fill", "cf-badge-emerald"),
                _ => ("Liquidez Operacional", "bi-bank2", "cf-badge-blue")
            };
        }

        private static string ClassificarHhi(int hhi)
        {
            if (hhi >= 2500) return "Alta Concentração";
            if (hhi >= 1500) return "Concentração Moderada";
            return "Diversificado";
        }

        private static decimal CalcularVariacaoPercentual(decimal atual, decimal anterior)
        {
            if (anterior == 0m) return atual == 0m ? 0m : 100m;
            return Math.Round(((atual - anterior) / Math.Abs(anterior)) * 100m, 1);
        }

        private static decimal CalcularDesvioPadrao(List<decimal> valores)
        {
            if (valores.Count <= 1) return 0m;
            var media = (double)valores.Average();
            var variancia = valores.Sum(v => Math.Pow((double)v - media, 2)) / valores.Count;
            return (decimal)Math.Sqrt(variancia);
        }

        private static ScoreSaudeFinanceiraViewModel CalcularScoreEInsights(DashboardViewModel d)
        {
            // Eixo 1: Poupança (meta 20% = 100 pts)
            var eixoPoupanca = d.Eficiencia.EntradasOperacionais > 0
                ? Math.Clamp(Math.Round((d.Eficiencia.TaxaPoupancaPercentual / 20m) * 100m, 0), 0m, 100m)
                : 0m;

            // Eixo 2: Liquidez / Runway (meta 6 meses = 85 pts, 12 meses = 100 pts)
            var eixoRunway = d.Eficiencia.RunwayMeses >= 12m ? 100m :
                             d.Eficiencia.RunwayMeses >= 6m ? 75m + ((d.Eficiencia.RunwayMeses - 6m) / 6m) * 25m :
                             Math.Clamp(Math.Round((d.Eficiencia.RunwayMeses / 6m) * 75m, 0), 0m, 75m);

            // Eixo 3: Equilíbrio Orçamentário 50/30/20 (penaliza rigidez > 65% ou gastos totais > 90% da renda)
            decimal eixo503020 = 100m;
            if (d.Eficiencia.EntradasOperacionais <= 0 && d.Eficiencia.SaidasOperacionais > 0)
            {
                eixo503020 = 20m;
            }
            else
            {
                var pesoEss = d.Orcamento.PesoEssenciaisSobreRendaPercentual;
                var pesoTotal = d.Orcamento.PesoEssenciaisSobreRendaPercentual + d.Orcamento.PesoFlexiveisSobreRendaPercentual;
                if (pesoEss > 55m) eixo503020 -= Math.Min(40m, (pesoEss - 55m) * 1.4m);
                if (pesoTotal > 80m) eixo503020 -= Math.Min(45m, (pesoTotal - 80m) * 1.5m);
                eixo503020 = Math.Clamp(Math.Round(eixo503020, 0), 0m, 100m);
            }

            // Eixo 4: Estabilidade & Risco (CV de despesas + HHI + anomalias)
            decimal eixoEstabilidade = 100m;
            if (d.Risco.CvDespesas6MPercentual > 20m)
                eixoEstabilidade -= Math.Min(35m, (d.Risco.CvDespesas6MPercentual - 20m) * 0.8m);
            if (d.Risco.HhiDespesas > 2500)
                eixoEstabilidade -= Math.Min(25m, (d.Risco.HhiDespesas - 2500) / 150m);
            eixoEstabilidade -= Math.Min(30m, d.Risco.AnomaliasDetectadasCount * 10m);
            eixoEstabilidade = Math.Clamp(Math.Round(eixoEstabilidade, 0), 0m, 100m);

            // Eixo 5: Solvência & Governança Fiscal
            decimal eixoSolvencia = 100m;
            if (d.Patrimonio.PassivosExigibilidades > 0 && d.Patrimonio.AtivosTotais > 0)
            {
                var alavancagem = (d.Patrimonio.PassivosExigibilidades / d.Patrimonio.AtivosTotais) * 100m;
                eixoSolvencia -= Math.Min(45m, alavancagem * 0.6m);
            }
            else if (d.Patrimonio.PatrimonioLiquido < 0)
            {
                eixoSolvencia -= 50m;
            }
            if (d.GovernancaPj.RecebiveisVencidosCount > 0) eixoSolvencia -= 15m;
            if (d.GovernancaPj.DasPendentesAnoCount > 0) eixoSolvencia -= 15m;
            if (d.GovernancaPj.PercentualTetoMei >= 85m) eixoSolvencia -= 10m;
            eixoSolvencia = Math.Clamp(Math.Round(eixoSolvencia, 0), 0m, 100m);

            var nota = (int)Math.Round(
                eixoPoupanca * 0.25m +
                eixoRunway * 0.25m +
                eixo503020 * 0.20m +
                eixoEstabilidade * 0.15m +
                eixoSolvencia * 0.15m);

            nota = Math.Clamp(nota, 0, 100);

            var (rating, diagnostico, cor) = nota switch
            {
                >= 85 => ("AAA", "Estrutura patrimonial de excelência e alta geração de caixa.", "#10B981"),
                >= 75 => ("AA", "Saúde financeira sólida, com boa margem de acumulação.", "#0D9488"),
                >= 65 => ("A", "Equilíbrio positivo, com pontos pontuais de otimização.", "#2563EB"),
                >= 50 => ("BBB", "Atenção à compressão de margem ou rigidez de custos.", "#F59E0B"),
                >= 35 => ("BB", "Sinal de alerta: baixa reserva ou déficit operacional.", "#F97316"),
                _ => ("C", "Risco elevado de liquidez: priorize ajuste imediato de caixa.", "#EF4444")
            };

            var insights = new List<InsightFinanceiroViewModel>();

            // Insight 1: Meta de 20% de acumulação
            if (d.Eficiencia.EntradasOperacionais > 0)
            {
                if (d.Eficiencia.TaxaPoupancaPercentual >= 20m)
                {
                    insights.Add(new InsightFinanceiroViewModel
                    {
                        Severidade = "success",
                        Icone = "bi-trophy-fill",
                        Titulo = $"Meta de 20% atingida ({d.Eficiencia.TaxaPoupancaPercentual:N1}%)",
                        Descricao = $"Você superou a meta mínima de poupança em {d.Eficiencia.DiferencaParaMeta:C} neste período.",
                        AcaoTexto = "Ver Lançamentos",
                        AcaoUrl = "/Lancamentos"
                    });
                }
                else
                {
                    insights.Add(new InsightFinanceiroViewModel
                    {
                        Severidade = "warning",
                        Icone = "bi-bullseye",
                        Titulo = $"Hiato na meta de 20% ({d.Eficiencia.TaxaPoupancaPercentual:N1}% atual)",
                        Descricao = $"Faltam {Math.Abs(d.Eficiencia.DiferencaParaMeta):C} de fluxo livre para alcançar os {d.Eficiencia.ValorMetaPoupanca:C} recomendados.",
                        AcaoTexto = "Analisar Saídas",
                        AcaoUrl = "/Lancamentos"
                    });
                }
            }

            // Insight 2: Anomalia estatística (Z-Score)
            var principalAnomalia = d.DespesasPorCategoria.FirstOrDefault(c => c.IsAnomaliaEstatistica);
            if (principalAnomalia != null)
            {
                insights.Add(new InsightFinanceiroViewModel
                {
                    Severidade = "danger",
                    Icone = "bi-graph-up-arrow",
                    Titulo = $"Desvio estatístico em {principalAnomalia.CategoriaNome}",
                    Descricao = $"Gasto de {principalAnomalia.Total:C} está {principalAnomalia.VariacaoVsMediaPercentual:+0.0;-0.0}% acima da média dos últimos 6 meses ({principalAnomalia.Media6Meses:C}).",
                    AcaoTexto = "Auditar",
                    AcaoUrl = "/Home/Diagnostico"
                });
            }

            // Insight 3: Governança MEI / Recebíveis
            if (d.GovernancaPj.RecebiveisVencidosCount > 0 || d.GovernancaPj.PercentualTetoMei >= 80m)
            {
                insights.Add(new InsightFinanceiroViewModel
                {
                    Severidade = "warning",
                    Icone = "bi-building-exclamation",
                    Titulo = d.GovernancaPj.RecebiveisVencidosCount > 0
                        ? $"{d.GovernancaPj.RecebiveisVencidosCount} recebível(is) vencido(s) ({d.GovernancaPj.RecebiveisVencidosTotal:C})"
                        : $"Teto MEI em {d.GovernancaPj.PercentualTetoMei:N1}% do limite anual",
                    Descricao = "Acompanhe o pipeline de prefeituras, emissão de NFS-e e o limite anual de faturamento.",
                    AcaoTexto = "Abrir Gestão MEI",
                    AcaoUrl = "/Mei"
                });
            }

            // Insight 4: Desbalanço de transferências internas
            if (Math.Abs(d.Risco.DesbalancoTransferenciasMes) >= 1m)
            {
                insights.Add(new InsightFinanceiroViewModel
                {
                    Severidade = "info",
                    Icone = "bi-arrow-left-right",
                    Titulo = $"Desbalanço de transferências internas ({d.Risco.DesbalancoTransferenciasMes:C})",
                    Descricao = "Há diferença entre entradas e saídas marcadas como transferência interna no mês.",
                    AcaoTexto = "Conciliar",
                    AcaoUrl = "/Home/Diagnostico"
                });
            }

            // Insight 5: Runway / Reserva
            if (insights.Count < 4)
            {
                insights.Add(new InsightFinanceiroViewModel
                {
                    Severidade = d.Eficiencia.RunwayMeses >= 6m ? "success" : "info",
                    Icone = "bi-shield-check",
                    Titulo = $"Autonomia de liquidez de {d.Eficiencia.RunwayMeses:N1} meses",
                    Descricao = $"Reserva líquida de {d.Eficiencia.LiquidezDisponivelReserva:C} frente ao Burn Rate próprio de {d.Eficiencia.BurnRateMedio6Meses:C}/mês ({d.Eficiencia.RunwayPatrimonioLiquidoMeses:N1}m pós-passivo).",
                    AcaoTexto = "Ver Carteiras",
                    AcaoUrl = "/Contas"
                });
            }

            return new ScoreSaudeFinanceiraViewModel
            {
                NotaGlobal = nota,
                Rating = rating,
                DiagnosticoCurto = diagnostico,
                CorStatus = cor,
                EixoPoupanca = Math.Round(eixoPoupanca, 0),
                EixoLiquidezRunway = Math.Round(eixoRunway, 0),
                EixoRigidez503020 = Math.Round(eixo503020, 0),
                EixoEstabilidadeRisco = Math.Round(eixoEstabilidade, 0),
                EixoSolvenciaCompliance = Math.Round(eixoSolvencia, 0),
                Insights = insights.Take(4).ToList()
            };
        }
    }
}
