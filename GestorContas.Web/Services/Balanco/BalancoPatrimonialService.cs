using GestorContas.Web.Data;
using GestorContas.Web.Models;
using GestorContas.Web.Models.Enums;
using GestorContas.Web.Models.Patrimonio;
using GestorContas.Web.Models.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace GestorContas.Web.Services.Balanco
{
    public class BalancoPatrimonialService : IBalancoPatrimonialService
    {
        private readonly AppDbContext _context;

        public BalancoPatrimonialService(AppDbContext context)
        {
            _context = context;
        }

        public async Task<BalancoPatrimonialViewModel> ConstruirBalancoAsync(int? ano)
        {
            var contas = await _context.Contas.AsNoTracking().OrderBy(c => c.Nome).ToListAsync();
            var lancamentos = await _context.Lancamentos
                .AsNoTracking()
                .Include(l => l.Categoria)
                .Include(l => l.Conta)
                .ToListAsync();
            var prefeituras = await _context.Prefeituras
                .AsNoTracking()
                .Include(p => p.Cliente)
                .ToListAsync();
            var relatoriosMei = await _context.MeiRelatoriosMensais.AsNoTracking().ToListAsync();
            var declaracoesMei = await _context.MeiDeclaracoesAnuais.AsNoTracking().ToListAsync();
            var bens = await _context.BensDireitosPatrimoniais.AsNoTracking().OrderBy(b => b.GrupoIrpf).ThenBy(b => b.Descricao).ToListAsync();
            var snapshots = await _context.SaldosFechamentoAnualContas.AsNoTracking().ToListAsync();

            var anosSet = new HashSet<int> { 2024, 2025, 2026, DateTime.Today.Year };
            foreach (var l in lancamentos)
                if (l.Data.Year >= 2024) anosSet.Add(l.Data.Year);
            foreach (var p in prefeituras)
            {
                var d = p.DataRecebimentoEfetivo ?? p.DataEmissaoNota ?? p.VencimentoDaParcela ?? p.Data;
                if (d.HasValue && d.Value.Year >= 2024) anosSet.Add(d.Value.Year);
            }
            foreach (var r in relatoriosMei)
                if (r.Ano >= 2024) anosSet.Add(r.Ano);
            foreach (var d in declaracoesMei)
                if (d.AnoCalendario >= 2024) anosSet.Add(d.AnoCalendario);
            foreach (var b in bens)
                if (b.AnoAquisicao >= 2024) anosSet.Add(b.AnoAquisicao);
            foreach (var s in snapshots)
                if (s.Ano >= 2024) anosSet.Add(s.Ano);

            var anosDisponiveis = anosSet.OrderByDescending(x => x).ToList();

            int anoSelecionado;
            if (ano.HasValue && anosDisponiveis.Contains(ano.Value))
            {
                anoSelecionado = ano.Value;
            }
            else
            {
                bool anoCorrenteTemLancamentos = lancamentos.Any(l => l.Data.Year == DateTime.Today.Year);
                anoSelecionado = anoCorrenteTemLancamentos
                    ? DateTime.Today.Year
                    : (anosDisponiveis.Contains(DateTime.Today.Year - 1) ? DateTime.Today.Year - 1 : anosDisponiveis.First());
            }

            var snapshotsLookup = snapshots.ToDictionary(s => (s.ContaId, s.Ano));

            decimal ObterSaldoContaEm31Dez(Conta conta, int anoAlvo)
            {
                if (snapshotsLookup.TryGetValue((conta.Id, anoAlvo), out var snap))
                    return Math.Round(snap.SaldoEm31Dez, 2);

                var dataCorte = new DateTime(anoAlvo, 12, 31);
                var mov = lancamentos
                    .Where(l => l.ContaId == conta.Id && l.Data.Date <= dataCorte)
                    .Sum(l => l.Tipo == TipoLancamento.Entrada ? l.Valor : -l.Valor);

                return Math.Round(conta.SaldoInicial + mov, 2);
            }

            ResumoAnualBalancoDto CalcularResumoAno(int anoAlvo)
            {
                decimal liq = 0m, rf = 0m, rv = 0m, passivosOp = 0m, passivosIso = 0m;

                foreach (var c in contas)
                {
                    decimal saldo = ObterSaldoContaEm31Dez(c, anoAlvo);
                    if (!c.ConsiderarNoDiagnostico)
                    {
                        if (saldo < 0)
                            passivosIso += Math.Abs(saldo);
                        continue;
                    }

                    if (c.ClassePatrimonial == ClassePatrimonialConta.PassivoCredito || saldo < 0)
                    {
                        if (saldo < 0)
                            passivosOp += Math.Abs(saldo);
                        else
                            liq += saldo;
                    }
                    else
                    {
                        switch (c.ClassePatrimonial)
                        {
                            case ClassePatrimonialConta.LiquidezOperacional:
                                liq += saldo;
                                break;
                            case ClassePatrimonialConta.RendaFixaReserva:
                                rf += saldo;
                                break;
                            case ClassePatrimonialConta.RendaVariavelCripto:
                                rv += saldo;
                                break;
                        }
                    }
                }

                decimal bensAno = bens
                    .Where(b => b.AnoAquisicao <= anoAlvo && (!b.AnoBaixa.HasValue || b.AnoBaixa.Value >= anoAlvo))
                    .Sum(b => b.ValorMercadoEstimado > 0 ? b.ValorMercadoEstimado : b.ValorCustoIrpf);

                var lancsLimposAno = lancamentos
                    .Where(l => l.Data.Year == anoAlvo
                        && l.Conta != null && l.Conta.ConsiderarNoDiagnostico
                        && !l.EhReembolsoTerceiros
                        && l.Categoria != null && !l.Categoria.ParaTransferencia
                        && l.Categoria.TipoFluxo != TipoFluxoCategoria.ReembolsoOuRepasseTerceiros
                        && l.Categoria.TipoFluxo != TipoFluxoCategoria.EmprestimoOuAmortizacao)
                    .ToList();

                decimal recAno = lancsLimposAno.Where(l => l.Tipo == TipoLancamento.Entrada).Sum(l => l.Valor);
                decimal despAno = lancsLimposAno.Where(l => l.Tipo == TipoLancamento.Saida).Sum(l => l.Valor);

                var decl = declaracoesMei.FirstOrDefault(d => d.AnoCalendario == anoAlvo && d.Transmitida);
                decimal fatMei = 0m;
                if (decl != null)
                {
                    fatMei = decl.ReceitaTotal;
                }
                else
                {
                    var somaRel = relatoriosMei.Where(r => r.Ano == anoAlvo).Sum(r => r.TotalGeral);
                    var somaPref = prefeituras
                        .Where(p => !p.Entrada && p.ConsiderarNoFaturamentoMei && p.Cliente != null && p.Cliente.ContabilizarNoMei)
                        .Where(p => (p.DataRecebimentoEfetivo ?? p.DataEmissaoNota ?? p.VencimentoDaParcela ?? p.Data)?.Year == anoAlvo)
                        .Sum(p => p.Valor ?? 0m);
                    fatMei = Math.Max(somaRel, somaPref);
                }

                return new ResumoAnualBalancoDto
                {
                    Ano = anoAlvo,
                    AtivosLiquidez = Math.Round(liq, 2),
                    AtivosRendaFixa = Math.Round(rf, 2),
                    AtivosRendaVariavel = Math.Round(rv, 2),
                    AtivosBensImobilizados = Math.Round(bensAno, 2),
                    PassivosOperacionais = Math.Round(passivosOp, 2),
                    PassivosIsolados = Math.Round(passivosIso, 2),
                    ReceitaOperacionalAno = Math.Round(recAno, 2),
                    DespesaOperacionalAno = Math.Round(despAno, 2),
                    FaturamentoMeiAno = Math.Round(fatMei, 2)
                };
            }

            var evolucao = anosDisponiveis
                .OrderBy(a => a)
                .Select(CalcularResumoAno)
                .ToList();

            var fechamentoAtual = evolucao.First(e => e.Ano == anoSelecionado);
            var fechamentoAnterior = evolucao.FirstOrDefault(e => e.Ano == anoSelecionado - 1)
                ?? CalcularResumoAno(anoSelecionado - 1);

            decimal varPl = Math.Round(fechamentoAtual.PatrimonioLiquidoOperacional - fechamentoAnterior.PatrimonioLiquidoOperacional, 2);
            decimal? varPlPct = fechamentoAnterior.PatrimonioLiquidoOperacional != 0m
                ? Math.Round((varPl / Math.Abs(fechamentoAnterior.PatrimonioLiquidoOperacional)) * 100m, 1)
                : null;
            decimal varPassivoIso = Math.Round(fechamentoAtual.PassivosIsolados - fechamentoAnterior.PassivosIsolados, 2);

            var liqList = new List<LinhaContaBalancoDto>();
            var rfList = new List<LinhaContaBalancoDto>();
            var rvList = new List<LinhaContaBalancoDto>();
            var passList = new List<LinhaContaBalancoDto>();
            var isoList = new List<LinhaContaBalancoDto>();

            decimal ativosPf = 0m, ativosPj = 0m, passPf = 0m, passPj = 0m;
            decimal totalAtivosParaPart = fechamentoAtual.TotalAtivos > 0 ? fechamentoAtual.TotalAtivos : 1m;

            foreach (var c in contas)
            {
                decimal sAtual = ObterSaldoContaEm31Dez(c, anoSelecionado);
                decimal sAnt = ObterSaldoContaEm31Dez(c, anoSelecionado - 1);
                snapshotsLookup.TryGetValue((c.Id, anoSelecionado), out var snapAtual);

                var linha = new LinhaContaBalancoDto
                {
                    ContaId = c.Id,
                    Nome = c.Nome,
                    Titularidade = c.Titularidade,
                    ClassePatrimonial = c.ClassePatrimonial,
                    SaldoAnoAnterior = sAnt,
                    SaldoAnoSelecionado = sAtual,
                    ParticipacaoPct = Math.Round((Math.Abs(sAtual) / totalAtivosParaPart) * 100m, 1),
                    UsaSnapshotManual = snapAtual != null,
                    ObservacaoSnapshot = snapAtual?.Observacao
                };

                if (!c.ConsiderarNoDiagnostico)
                {
                    isoList.Add(linha);
                    continue;
                }

                if (c.ClassePatrimonial == ClassePatrimonialConta.PassivoCredito || sAtual < 0)
                {
                    if (sAtual < 0)
                    {
                        passList.Add(linha);
                        if (c.Titularidade == TitularidadeConta.PessoaFisica) passPf += Math.Abs(sAtual);
                        else passPj += Math.Abs(sAtual);
                    }
                    else
                    {
                        liqList.Add(linha);
                        if (c.Titularidade == TitularidadeConta.PessoaFisica) ativosPf += sAtual;
                        else ativosPj += sAtual;
                    }
                    continue;
                }

                if (c.Titularidade == TitularidadeConta.PessoaFisica) ativosPf += sAtual;
                else ativosPj += sAtual;

                switch (c.ClassePatrimonial)
                {
                    case ClassePatrimonialConta.LiquidezOperacional:
                        liqList.Add(linha);
                        break;
                    case ClassePatrimonialConta.RendaFixaReserva:
                        rfList.Add(linha);
                        break;
                    case ClassePatrimonialConta.RendaVariavelCripto:
                        rvList.Add(linha);
                        break;
                }
            }

            var bensVigentes = bens
                .Where(b => b.AnoAquisicao <= anoSelecionado && (!b.AnoBaixa.HasValue || b.AnoBaixa.Value >= anoSelecionado))
                .ToList();

            foreach (var b in bensVigentes)
            {
                decimal val = b.ValorMercadoEstimado > 0 ? b.ValorMercadoEstimado : b.ValorCustoIrpf;
                if (b.Titularidade == TitularidadeConta.PessoaFisica) ativosPf += val;
                else ativosPj += val;
            }

            // DRE Sintética do Ano Selecionado
            var lancsAnoSel = lancamentos
                .Where(l => l.Data.Year == anoSelecionado
                    && l.Conta != null && l.Conta.ConsiderarNoDiagnostico
                    && !l.EhReembolsoTerceiros
                    && l.Categoria != null && !l.Categoria.ParaTransferencia
                    && l.Categoria.TipoFluxo != TipoFluxoCategoria.ReembolsoOuRepasseTerceiros
                    && l.Categoria.TipoFluxo != TipoFluxoCategoria.EmprestimoOuAmortizacao)
                .ToList();

            decimal recPf = lancsAnoSel.Where(l => l.Tipo == TipoLancamento.Entrada && l.Conta!.Titularidade == TitularidadeConta.PessoaFisica).Sum(l => l.Valor);
            decimal recPj = lancsAnoSel.Where(l => l.Tipo == TipoLancamento.Entrada && l.Conta!.Titularidade == TitularidadeConta.PessoaJuridica).Sum(l => l.Valor);
            decimal despEss = lancsAnoSel.Where(l => l.Tipo == TipoLancamento.Saida && l.Categoria!.NaturezaOrcamentaria == NaturezaOrcamentariaCategoria.Essencial).Sum(l => l.Valor);
            decimal despFlex = lancsAnoSel.Where(l => l.Tipo == TipoLancamento.Saida && l.Categoria!.NaturezaOrcamentaria == NaturezaOrcamentariaCategoria.Flexivel).Sum(l => l.Valor);
            decimal impDas = lancsAnoSel.Where(l => l.Tipo == TipoLancamento.Saida && l.Categoria!.EhImpostoMei && l.Conta!.Titularidade == TitularidadeConta.PessoaJuridica).Sum(l => l.Valor);

            return new BalancoPatrimonialViewModel
            {
                AnoSelecionado = anoSelecionado,
                AnosDisponiveis = anosDisponiveis,
                DataCorteSelecionada = new DateTime(anoSelecionado, 12, 31),
                EvolucaoAnual = evolucao,
                FechamentoAtual = fechamentoAtual,
                FechamentoAnterior = fechamentoAnterior,
                VariacaoPlOperacionalValor = varPl,
                VariacaoPlOperacionalPct = varPlPct,
                VariacaoPassivoIsoladoValor = varPassivoIso,
                AtivosPf = Math.Round(ativosPf, 2),
                AtivosPj = Math.Round(ativosPj, 2),
                PlOperacionalPf = Math.Round(ativosPf - passPf, 2),
                PlOperacionalPj = Math.Round(ativosPj - passPj, 2),
                ContasAtivoLiquidez = liqList,
                ContasAtivoRendaFixa = rfList,
                ContasAtivoRendaVariavel = rvList,
                ContasPassivoOperacional = passList,
                ContasIsoladas = isoList,
                BensImobilizadosVigentes = bensVigentes,
                TodasContas = contas,
                ReceitasPf = Math.Round(recPf, 2),
                ReceitasPj = Math.Round(recPj, 2),
                DespesasEssenciais = Math.Round(despEss, 2),
                DespesasFlexiveis = Math.Round(despFlex, 2),
                ImpostosDasPj = Math.Round(impDas, 2),
                SuperavitOperacional = Math.Round((recPf + recPj) - (despEss + despFlex), 2)
            };
        }

        public async Task SalvarBemAsync(BemDireitoPatrimonial bem)
        {
            if (bem.Id == 0)
            {
                bem.DataAtualizacao = DateTime.UtcNow;
                _context.BensDireitosPatrimoniais.Add(bem);
                await _context.SaveChangesAsync();
                return;
            }

            var existente = await _context.BensDireitosPatrimoniais.FindAsync(bem.Id);
            if (existente == null)
            {
                bem.Id = 0;
                bem.DataAtualizacao = DateTime.UtcNow;
                _context.BensDireitosPatrimoniais.Add(bem);
                await _context.SaveChangesAsync();
                return;
            }

            existente.Descricao = bem.Descricao;
            existente.GrupoIrpf = bem.GrupoIrpf;
            existente.CodigoIrpf = bem.CodigoIrpf;
            existente.Titularidade = bem.Titularidade;
            existente.CnpjRelacionado = bem.CnpjRelacionado;
            existente.DiscriminacaoIrpf = bem.DiscriminacaoIrpf;
            existente.AnoAquisicao = bem.AnoAquisicao;
            existente.AnoBaixa = bem.AnoBaixa;
            existente.ValorCustoIrpf = bem.ValorCustoIrpf;
            existente.ValorMercadoEstimado = bem.ValorMercadoEstimado;
            existente.DataAtualizacao = DateTime.UtcNow;
            await _context.SaveChangesAsync();
        }

        public async Task ExcluirBemAsync(int id)
        {
            var bem = await _context.BensDireitosPatrimoniais.FindAsync(id);
            if (bem == null) return;
            _context.BensDireitosPatrimoniais.Remove(bem);
            await _context.SaveChangesAsync();
        }

        public async Task SalvarSnapshotContaAsync(int contaId, int ano, decimal saldoEm31Dez, string? observacao)
        {
            var existente = await _context.SaldosFechamentoAnualContas
                .FirstOrDefaultAsync(s => s.ContaId == contaId && s.Ano == ano);

            if (existente == null)
            {
                _context.SaldosFechamentoAnualContas.Add(new SaldoFechamentoAnualConta
                {
                    ContaId = contaId,
                    Ano = ano,
                    SaldoEm31Dez = saldoEm31Dez,
                    Observacao = observacao,
                    DataAtualizacao = DateTime.UtcNow
                });
            }
            else
            {
                existente.SaldoEm31Dez = saldoEm31Dez;
                existente.Observacao = observacao;
                existente.DataAtualizacao = DateTime.UtcNow;
            }

            await _context.SaveChangesAsync();
        }

        public async Task RemoverSnapshotContaAsync(int contaId, int ano)
        {
            var existente = await _context.SaldosFechamentoAnualContas
                .FirstOrDefaultAsync(s => s.ContaId == contaId && s.Ano == ano);
            if (existente == null) return;

            _context.SaldosFechamentoAnualContas.Remove(existente);
            await _context.SaveChangesAsync();
        }
    }
}
