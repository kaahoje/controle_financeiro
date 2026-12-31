using System.Globalization;
using GestorContas.Web.Data;
using GestorContas.Web.Models;
using GestorContas.Web.Models.Enums;
using GestorContas.Web.Models.Projecao;
using GestorContas.Web.Models.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace GestorContas.Web.Services.Projecao
{
    public class ProjecaoFuturoService : IProjecaoFuturoService
    {
        private readonly AppDbContext _context;
        private static readonly CultureInfo PtBr = new("pt-BR");

        public ProjecaoFuturoService(AppDbContext context)
        {
            _context = context;
        }

        public async Task<ProjecaoFuturoViewModel> GerarProjecaoCompletaAsync()
        {
            var config = await ObterOuCriarConfiguracaoAsync();
            var elementos = await _context.ElementosProjecaoFuturo
                .AsNoTracking()
                .OrderByDescending(e => e.AtivoNoCenario)
                .ThenBy(e => e.Prioridade)
                .ThenBy(e => e.PrazoMeses)
                .ToListAsync();

            var contas = await _context.Contas.AsNoTracking().ToListAsync();
            var lancamentos = await _context.Lancamentos
                .AsNoTracking()
                .Include(l => l.Categoria)
                .Include(l => l.Conta)
                .ToListAsync();

            // 1. Posição Patrimonial Atual (Marco Zero)
            var dataRef = lancamentos.Any()
                ? lancamentos.Max(l => l.Data).Date
                : DateTime.Today;

            var saldosPorConta = contas.ToDictionary(
                c => c.Id,
                c => c.SaldoInicial + lancamentos
                    .Where(l => l.ContaId == c.Id)
                    .Sum(l => l.Tipo == TipoLancamento.Entrada ? l.Valor : -l.Valor));

            decimal patrimonioLiquido = 0m;
            decimal reservaLiquidez = 0m;
            decimal passivosCredito = 0m;
            decimal passivosIsolados = 0m;

            foreach (var conta in contas)
            {
                var saldo = saldosPorConta.GetValueOrDefault(conta.Id, 0m);
                if (!conta.ConsiderarNoDiagnostico)
                {
                    if (saldo < 0)
                        passivosIsolados += Math.Abs(saldo);
                    continue;
                }

                patrimonioLiquido += saldo;
                if (conta.ClassePatrimonial == ClassePatrimonialConta.LiquidezOperacional ||
                    conta.ClassePatrimonial == ClassePatrimonialConta.RendaFixaReserva)
                {
                    reservaLiquidez += saldo;
                }
                else if (conta.ClassePatrimonial == ClassePatrimonialConta.PassivoCredito && saldo < 0)
                {
                    passivosCredito += Math.Abs(saldo);
                }
            }

            // 2. Série Histórica Limpa (12 meses até o mês de referência)
            var lancamentosLimpos = lancamentos
                .Where(l =>
                    l.Conta != null &&
                    l.Conta.ConsiderarNoDiagnostico &&
                    !l.EhReembolsoTerceiros &&
                    l.Categoria != null &&
                    !l.Categoria.ParaTransferencia &&
                    l.Categoria.TipoFluxo != TipoFluxoCategoria.ReembolsoOuRepasseTerceiros &&
                    l.Categoria.TipoFluxo != TipoFluxoCategoria.EmprestimoOuAmortizacao)
                .ToList();

            var mesFim = new DateTime(dataRef.Year, dataRef.Month, 1);
            var mesInicio = mesFim.AddMonths(-11);

            var historico12M = new List<MesHistoricoProjecaoDto>();
            var despesasEssenciais6M = new List<decimal>();
            var despesasFlexiveis6M = new List<decimal>();

            for (int i = 0; i < 12; i++)
            {
                var mesAtual = mesInicio.AddMonths(i);
                var doMes = lancamentosLimpos
                    .Where(l => l.Data.Year == mesAtual.Year && l.Data.Month == mesAtual.Month)
                    .ToList();

                var renda = doMes.Where(l => l.Tipo == TipoLancamento.Entrada).Sum(l => l.Valor);
                var despesa = doMes.Where(l => l.Tipo == TipoLancamento.Saida).Sum(l => l.Valor);

                historico12M.Add(new MesHistoricoProjecaoDto
                {
                    Competencia = mesAtual.ToString("yyyy-MM"),
                    Label = mesAtual.ToString("MMM/yy", PtBr),
                    RendaLimpa = renda,
                    DespesaLimpa = despesa
                });

                if (i >= 6)
                {
                    despesasEssenciais6M.Add(doMes
                        .Where(l => l.Tipo == TipoLancamento.Saida && l.Categoria!.NaturezaOrcamentaria == NaturezaOrcamentariaCategoria.Essencial)
                        .Sum(l => l.Valor));
                    despesasFlexiveis6M.Add(doMes
                        .Where(l => l.Tipo == TipoLancamento.Saida && l.Categoria!.NaturezaOrcamentaria == NaturezaOrcamentariaCategoria.Flexivel)
                        .Sum(l => l.Valor));
                }
            }

            // Filtra meses sem movimentação apenas se houver meses zerados no início da série
            var mesesComMovimento12M = historico12M.Where(m => m.RendaLimpa > 0 || m.DespesaLimpa > 0).ToList();
            if (!mesesComMovimento12M.Any())
                mesesComMovimento12M = historico12M;

            var ultimos6M = mesesComMovimento12M.TakeLast(6).ToList();
            var rendas6M = ultimos6M.Select(m => m.RendaLimpa).ToList();
            var despesas6M = ultimos6M.Select(m => m.DespesaLimpa).ToList();

            // 3. Estimadores Estatísticos de Renda Variável
            decimal rendaAparada6M = CalcularMediaAparada(rendas6M);
            decimal media6M = rendas6M.Any() ? rendas6M.Average() : 0m;
            decimal desvioPadrao6M = CalcularDesvioPadrao(rendas6M);
            decimal pisoSeguro6M = Math.Max(0m, Math.Round(media6M - 0.5m * desvioPadrao6M, 2));
            decimal wma6M = CalcularMediaPonderada(rendas6M);
            decimal media12M = mesesComMovimento12M.Any() ? Math.Round(mesesComMovimento12M.Average(m => m.RendaLimpa), 2) : 0m;
            decimal cv6M = media6M > 0 ? Math.Round((desvioPadrao6M / media6M) * 100m, 1) : 0m;

            decimal despesaMedia6M = despesas6M.Any() ? Math.Round(despesas6M.Average(), 2) : 0m;
            decimal despesaMedia12M = mesesComMovimento12M.Any() ? Math.Round(mesesComMovimento12M.Average(m => m.DespesaLimpa), 2) : 0m;
            decimal despesaP75_6M = CalcularPercentil(despesas6M, 0.75m);

            var ultimoMesRef = historico12M.LastOrDefault(m => m.RendaLimpa > 0 && m.DespesaLimpa > 0)
                ?? mesesComMovimento12M.LastOrDefault()
                ?? new MesHistoricoProjecaoDto { Label = dataRef.ToString("MMM/yy", PtBr) };
            decimal rendaUltimoMes = Math.Round(ultimoMesRef.RendaLimpa, 2);
            decimal despesaUltimoMes = Math.Round(ultimoMesRef.DespesaLimpa, 2);

            decimal rendaBase = config.EstrategiaRenda switch
            {
                EstrategiaProjecaoRenda.MedianaAparada6Meses => rendaAparada6M,
                EstrategiaProjecaoRenda.ConservadoraDescontoVolatilidade => pisoSeguro6M,
                EstrategiaProjecaoRenda.MediaPonderadaRecente6Meses => wma6M,
                EstrategiaProjecaoRenda.MediaCiclo12Meses => media12M,
                EstrategiaProjecaoRenda.Manual => config.RendaManualBase ?? rendaAparada6M,
                EstrategiaProjecaoRenda.UltimoMesRealizado => rendaUltimoMes,
                _ => rendaAparada6M
            };

            decimal despesaBase = config.EstrategiaDespesa switch
            {
                EstrategiaProjecaoDespesa.Media6Meses => despesaMedia6M,
                EstrategiaProjecaoDespesa.Media12Meses => despesaMedia12M,
                EstrategiaProjecaoDespesa.Percentil75_6Meses => despesaP75_6M,
                EstrategiaProjecaoDespesa.Manual => config.DespesaManualBase ?? despesaMedia6M,
                EstrategiaProjecaoDespesa.UltimoMesRealizado => despesaUltimoMes,
                _ => despesaMedia6M
            };

            decimal fatorPisoHistorico = rendaAparada6M > 0
                ? Math.Clamp(pisoSeguro6M / rendaAparada6M, 0.75m, 0.95m)
                : 0.88m;

            decimal rendaConservadora = config.EstrategiaRenda == EstrategiaProjecaoRenda.Manual
                ? Math.Round(rendaBase * fatorPisoHistorico, 2)
                : Math.Min(pisoSeguro6M, Math.Round(rendaBase * 0.95m, 2));

            decimal rendaOtimista = Math.Round(rendaBase * config.FatorCenarioOtimistaRenda, 2);
            decimal despesaConservadora = Math.Round(despesaBase * 1.05m, 2);
            decimal despesaOtimista = Math.Round(despesaBase * 0.95m, 2);

            var estimadores = new List<EstimadorRendaDto>
            {
                new()
                {
                    Estrategia = EstrategiaProjecaoRenda.MedianaAparada6Meses,
                    Nome = "Média Aparada 6M (Anti-Outlier)",
                    Subtitulo = "Remove o maior e o menor mês dos últimos 6M para neutralizar picos atípicos.",
                    Valor = rendaAparada6M,
                    Selecionado = config.EstrategiaRenda == EstrategiaProjecaoRenda.MedianaAparada6Meses,
                    Recomendado = true
                },
                new()
                {
                    Estrategia = EstrategiaProjecaoRenda.ConservadoraDescontoVolatilidade,
                    Nome = "Piso Seguro (μ - 0,5σ)",
                    Subtitulo = "Desconta metade do desvio padrão recente. Ideal para compromissos fixos longos.",
                    Valor = pisoSeguro6M,
                    Selecionado = config.EstrategiaRenda == EstrategiaProjecaoRenda.ConservadoraDescontoVolatilidade
                },
                new()
                {
                    Estrategia = EstrategiaProjecaoRenda.MediaPonderadaRecente6Meses,
                    Nome = "Média Ponderada 6M (WMA)",
                    Subtitulo = "Dá peso crescente aos meses mais recentes para capturar aceleração de receita.",
                    Valor = wma6M,
                    Selecionado = config.EstrategiaRenda == EstrategiaProjecaoRenda.MediaPonderadaRecente6Meses
                },
                new()
                {
                    Estrategia = EstrategiaProjecaoRenda.MediaCiclo12Meses,
                    Nome = "Média Ciclo 12M",
                    Subtitulo = "Suaviza sazonalidade anual completa de contratos e recebimentos.",
                    Valor = media12M,
                    Selecionado = config.EstrategiaRenda == EstrategiaProjecaoRenda.MediaCiclo12Meses
                },
                new()
                {
                    Estrategia = EstrategiaProjecaoRenda.UltimoMesRealizado,
                    Nome = $"Último Mês ({ultimoMesRef.Label})",
                    Subtitulo = $"Replica receita ({rendaUltimoMes.ToString("C0", PtBr)}) e despesa ({despesaUltimoMes.ToString("C0", PtBr)}) do último mês.",
                    Valor = rendaUltimoMes,
                    DespesaAssociada = despesaUltimoMes,
                    Selecionado = config.EstrategiaRenda == EstrategiaProjecaoRenda.UltimoMesRealizado
                }
            };

            // 4. Simulação Mensal dos 3 Cenários + Ritmo do Último Mês (t = 1..HorizonteMeses)
            decimal patrimonioInicialSimulacao = config.IncluirPassivosIsoladosNaMeta
                ? patrimonioLiquido - passivosIsolados
                : patrimonioLiquido;

            decimal taxaMensal = config.TaxaRendimentoMensalReal / 100m;
            var ativos = elementos.Where(e => e.AtivoNoCenario).ToList();

            var simBase = SimularCenario(config.HorizonteMeses, patrimonioInicialSimulacao, rendaBase, despesaBase, taxaMensal, ativos, dataRef);
            var simCons = SimularCenario(config.HorizonteMeses, patrimonioInicialSimulacao, rendaConservadora, despesaConservadora, taxaMensal * 0.85m, ativos, dataRef);
            var simOtim = SimularCenario(config.HorizonteMeses, patrimonioInicialSimulacao, rendaOtimista, despesaOtimista, taxaMensal * 1.15m, ativos, dataRef);
            var simUltMes = SimularCenario(config.HorizonteMeses, patrimonioInicialSimulacao, rendaUltimoMes, despesaUltimoMes, taxaMensal, ativos, dataRef);

            var serieMensal = new List<PontoProjecaoMensalDto>(config.HorizonteMeses + 1)
            {
                new()
                {
                    MesIndice = 0,
                    Label = "Atual",
                    PatrimonioBase = Math.Round(patrimonioInicialSimulacao, 2),
                    PatrimonioConservador = Math.Round(patrimonioInicialSimulacao, 2),
                    PatrimonioOtimista = Math.Round(patrimonioInicialSimulacao, 2),
                    PatrimonioUltimoMes = Math.Round(patrimonioInicialSimulacao, 2),
                    FluxoLivreBase = Math.Round(rendaBase - despesaBase, 2),
                    FluxoLivreConservador = Math.Round(rendaConservadora - despesaConservadora, 2),
                    FluxoLivreOtimista = Math.Round(rendaOtimista - despesaOtimista, 2),
                    FluxoLivreUltimoMes = Math.Round(rendaUltimoMes - despesaUltimoMes, 2)
                }
            };

            for (int t = 1; t <= config.HorizonteMeses; t++)
            {
                var mesRef = dataRef.AddMonths(t);
                var b = simBase.Pontos[t - 1];
                var c = simCons.Pontos[t - 1];
                var o = simOtim.Pontos[t - 1];
                var u = simUltMes.Pontos[t - 1];

                serieMensal.Add(new PontoProjecaoMensalDto
                {
                    MesIndice = t,
                    Label = mesRef.ToString("MMM/yy", PtBr),
                    PatrimonioBase = b.Patrimonio,
                    PatrimonioConservador = c.Patrimonio,
                    PatrimonioOtimista = o.Patrimonio,
                    PatrimonioUltimoMes = u.Patrimonio,
                    FluxoLivreBase = b.FluxoLivre,
                    FluxoLivreConservador = c.FluxoLivre,
                    FluxoLivreOtimista = o.FluxoLivre,
                    FluxoLivreUltimoMes = u.FluxoLivre,
                    MarcosNoMes = b.Marcos.Any() ? string.Join(" • ", b.Marcos) : null
                });
            }

            // 5. Resumo Anual
            var resumoAnual = new List<ResumoAnualProjecaoDto>();
            int totalAnos = (int)Math.Ceiling(config.HorizonteMeses / 12.0);
            for (int ano = 1; ano <= totalAnos; ano++)
            {
                int idxIni = (ano - 1) * 12;
                int idxFim = Math.Min(ano * 12, config.HorizonteMeses) - 1;
                if (idxFim < idxIni) break;

                var sliceB = simBase.Pontos.Skip(idxIni).Take(idxFim - idxIni + 1).ToList();
                var sliceC = simCons.Pontos.Skip(idxIni).Take(idxFim - idxIni + 1).ToList();
                var sliceO = simOtim.Pontos.Skip(idxIni).Take(idxFim - idxIni + 1).ToList();
                var sliceU = simUltMes.Pontos.Skip(idxIni).Take(idxFim - idxIni + 1).ToList();

                resumoAnual.Add(new ResumoAnualProjecaoDto
                {
                    AnoNumero = ano,
                    AnoCalendario = dataRef.AddMonths(idxFim + 1).Year,
                    RendaAcumuladaBase = Math.Round(sliceB.Sum(x => x.RendaMes), 2),
                    DespesaAcumuladaBase = Math.Round(sliceB.Sum(x => x.DespesaMes), 2),
                    FluxoLivreAnualBase = Math.Round(sliceB.Sum(x => x.FluxoLivre), 2),
                    PatrimonioFimAnoBase = sliceB.Last().Patrimonio,
                    PatrimonioFimAnoConservador = sliceC.Last().Patrimonio,
                    PatrimonioFimAnoOtimista = sliceO.Last().Patrimonio,
                    PatrimonioFimAnoUltimoMes = sliceU.Last().Patrimonio,
                    ConquistasNoAno = sliceB.SelectMany(x => x.Marcos).Distinct().ToList()
                });
            }

            // 6. Diagnóstico de Viabilidade por Objetivo
            var capacidadeBase = rendaBase - despesaBase;
            var capacidadeCons = rendaConservadora - despesaConservadora;
            var diagnosticos = new List<DiagnosticoElementoProjecaoViewModel>();

            foreach (var elem in elementos.Where(e => e.Tipo == TipoElementoFuturo.ObjetivoAquisicao))
            {
                decimal saldoRestante = Math.Max(0m, elem.ValorAlvo - elem.CapitalInicialAlocado);
                decimal pmtNecessario = CalcularPmtObjetivo(elem.ValorAlvo, elem.CapitalInicialAlocado, taxaMensal, elem.PrazoMeses);

                simBase.MesesConquista.TryGetValue(elem.Id, out int mesConqBase);
                simCons.MesesConquista.TryGetValue(elem.Id, out int mesConqCons);

                int? mesBaseNullable = mesConqBase > 0 ? mesConqBase : null;
                int? mesConsNullable = mesConqCons > 0 ? mesConqCons : null;

                decimal impactoLiquidoPos = elem.EconomiaMensalPosConquista - elem.ParcelaFinanciamentoPosConquista;
                decimal comprometimentoConsPct = rendaConservadora > 0 && elem.ParcelaFinanciamentoPosConquista > 0
                    ? Math.Round((elem.ParcelaFinanciamentoPosConquista / rendaConservadora) * 100m, 1)
                    : 0m;

                decimal aportePlanejadoOuPmt = elem.AporteMensalPlanejado > 0 ? elem.AporteMensalPlanejado : pmtNecessario;

                StatusViabilidadeObjetivo status;
                string mensagem;

                if (capacidadeBase <= 0 && elem.CapitalInicialAlocado < elem.ValorAlvo)
                {
                    status = StatusViabilidadeObjetivo.InviavelNoCenarioAtual;
                    mensagem = "Capacidade de poupança mensal atual está zerada ou negativa. Ajuste despesas ou renda base antes de assumir este objetivo.";
                }
                else if (comprometimentoConsPct > 30m)
                {
                    status = StatusViabilidadeObjetivo.RiscoCapacidadeConservadora;
                    mensagem = $"Parcela pós-conquista consome {comprometimentoConsPct:N1}% da renda piso segura (recomendado até 30%). Considere aumentar a entrada ou o prazo.";
                }
                else if (elem.ParcelaFinanciamentoPosConquista > 0 && (capacidadeCons + impactoLiquidoPos) < 0)
                {
                    status = StatusViabilidadeObjetivo.RiscoCapacidadeConservadora;
                    mensagem = "No cenário conservador (Piso Seguro), a parcela pós-conquista supera sua folga mensal mesmo descontando a economia de aluguel.";
                }
                else if (aportePlanejadoOuPmt > capacidadeBase)
                {
                    status = StatusViabilidadeObjetivo.ViavelComAjustePrazo;
                    mensagem = $"O aporte necessário ({pmtNecessario:C2}/mês) excede a poupança base ({capacidadeBase:C2}/mês). Estenda o prazo ou aumente o capital inicial.";
                }
                else if (mesBaseNullable.HasValue && mesBaseNullable.Value > elem.PrazoMeses)
                {
                    status = StatusViabilidadeObjetivo.ViavelComAjustePrazo;
                    mensagem = $"Com o aporte planejado, a conquista ocorre no mês {mesBaseNullable.Value} (acima da meta de {elem.PrazoMeses} meses).";
                }
                else if (aportePlanejadoOuPmt > capacidadeCons)
                {
                    status = StatusViabilidadeObjetivo.RiscoCapacidadeConservadora;
                    mensagem = $"Viável na média base, mas aperta o orçamento em meses de baixa renda (Piso Seguro de {capacidadeCons:C2}/mês).";
                }
                else
                {
                    status = StatusViabilidadeObjetivo.ViavelNoPrazo;
                    mensagem = "Objetivo saudável: cabe tanto na média base quanto no piso seguro da sua renda variável.";
                }

                diagnosticos.Add(new DiagnosticoElementoProjecaoViewModel
                {
                    Elemento = elem,
                    SaldoRestanteMeta = Math.Round(saldoRestante, 2),
                    AporteNecessarioNoPrazo = Math.Round(pmtNecessario, 2),
                    MesConquistaEstimadoBase = mesBaseNullable,
                    MesConquistaEstimadoConservador = mesConsNullable,
                    DataEstimadaBase = mesBaseNullable.HasValue ? dataRef.AddMonths(mesBaseNullable.Value) : null,
                    DataEstimadaConservadora = mesConsNullable.HasValue ? dataRef.AddMonths(mesConsNullable.Value) : null,
                    ImpactoLiquidoPosConquista = Math.Round(impactoLiquidoPos, 2),
                    ComprometimentoRendaConservadoraPct = comprometimentoConsPct,
                    Status = status,
                    MensagemDiagnostico = mensagem
                });
            }

            return new ProjecaoFuturoViewModel
            {
                Configuracao = config,
                Elementos = elementos,
                DiagnosticosObjetivos = diagnosticos,
                DataReferencia = dataRef,
                PatrimonioLiquidoAtual = Math.Round(patrimonioLiquido, 2),
                ReservaLiquidezAtual = Math.Round(reservaLiquidez, 2),
                PassivosCreditoAtual = Math.Round(passivosCredito, 2),
                PassivosIsoladosAtual = Math.Round(passivosIsolados, 2),
                HistoricoMensal = historico12M,
                EstimadoresRenda = estimadores,
                RendaMedianaAparada6M = rendaAparada6M,
                RendaPisoSeguro6M = pisoSeguro6M,
                RendaWma6M = wma6M,
                RendaMedia12M = media12M,
                DesvioPadraoRenda6M = Math.Round(desvioPadrao6M, 2),
                CoeficienteVariacaoRenda6M = cv6M,
                MenorRenda6M = rendas6M.Any() ? rendas6M.Min() : 0m,
                MaiorRenda6M = rendas6M.Any() ? rendas6M.Max() : 0m,
                DespesaMedia6M = despesaMedia6M,
                DespesaMedia12M = despesaMedia12M,
                DespesaPercentil75_6M = despesaP75_6M,
                DespesaEssencialMedia6M = despesasEssenciais6M.Any() ? Math.Round(despesasEssenciais6M.Average(), 2) : 0m,
                DespesaFlexivelMedia6M = despesasFlexiveis6M.Any() ? Math.Round(despesasFlexiveis6M.Average(), 2) : 0m,
                ReservaIdealRecomendada = Math.Round(despesaBase * config.ReservaMinimaSegurancaMeses, 2),
                RendaBaseAplicada = Math.Round(rendaBase, 2),
                RendaConservadoraAplicada = Math.Round(rendaConservadora, 2),
                RendaOtimistaAplicada = Math.Round(rendaOtimista, 2),
                DespesaBaseAplicada = Math.Round(despesaBase, 2),
                DespesaConservadoraAplicada = Math.Round(despesaConservadora, 2),
                DespesaOtimistaAplicada = Math.Round(despesaOtimista, 2),
                TotalAportesObjetivosAtivos = Math.Round(ativos
                    .Where(e => e.Tipo == TipoElementoFuturo.ObjetivoAquisicao)
                    .Sum(e => e.AporteMensalPlanejado), 2),
                PatrimonioFinalBase = serieMensal.Last().PatrimonioBase,
                PatrimonioFinalConservador = serieMensal.Last().PatrimonioConservador,
                PatrimonioFinalOtimista = serieMensal.Last().PatrimonioOtimista,
                UltimoMesCompetenciaLabel = ultimoMesRef.Label,
                RendaUltimoMes = rendaUltimoMes,
                DespesaUltimoMes = despesaUltimoMes,
                PatrimonioFinalUltimoMes = serieMensal.Last().PatrimonioUltimoMes,
                SerieMensal = serieMensal,
                ResumoAnual = resumoAnual
            };
        }

        public async Task SalvarConfiguracaoAsync(ProjecaoConfiguracao configuracao)
        {
            var atual = await ObterOuCriarConfiguracaoAsync();
            atual.HorizonteMeses = Math.Clamp(configuracao.HorizonteMeses, 6, 360);
            atual.EstrategiaRenda = configuracao.EstrategiaRenda;
            atual.RendaManualBase = configuracao.EstrategiaRenda == EstrategiaProjecaoRenda.Manual
                ? configuracao.RendaManualBase
                : null;
            atual.EstrategiaDespesa = configuracao.EstrategiaDespesa;
            atual.DespesaManualBase = configuracao.EstrategiaDespesa == EstrategiaProjecaoDespesa.Manual
                ? configuracao.DespesaManualBase
                : null;
            atual.TaxaRendimentoMensalReal = Math.Clamp(configuracao.TaxaRendimentoMensalReal, 0m, 5m);
            atual.ReservaMinimaSegurancaMeses = Math.Clamp(configuracao.ReservaMinimaSegurancaMeses, 1, 36);
            atual.FatorCenarioOtimistaRenda = Math.Clamp(configuracao.FatorCenarioOtimistaRenda, 1.01m, 2.50m);
            atual.IncluirPassivosIsoladosNaMeta = configuracao.IncluirPassivosIsoladosNaMeta;
            atual.DataAtualizacao = DateTime.UtcNow;

            await _context.SaveChangesAsync();
        }

        public async Task<ElementoProjecaoFuturo> SalvarElementoAsync(ElementoProjecaoFuturo elemento)
        {
            elemento.PrazoMeses = Math.Max(1, elemento.PrazoMeses);
            elemento.MesInicio = Math.Max(1, elemento.MesInicio);

            if (elemento.Id == 0)
            {
                elemento.DataCriacao = DateTime.UtcNow;
                elemento.DataAtualizacao = DateTime.UtcNow;
                _context.ElementosProjecaoFuturo.Add(elemento);
                await _context.SaveChangesAsync();
                return elemento;
            }

            var existente = await _context.ElementosProjecaoFuturo.FindAsync(elemento.Id);
            if (existente == null)
            {
                elemento.Id = 0;
                elemento.DataCriacao = DateTime.UtcNow;
                elemento.DataAtualizacao = DateTime.UtcNow;
                _context.ElementosProjecaoFuturo.Add(elemento);
                await _context.SaveChangesAsync();
                return elemento;
            }

            existente.Titulo = elemento.Titulo;
            existente.Descricao = elemento.Descricao;
            existente.Tipo = elemento.Tipo;
            existente.CategoriaObjetivo = elemento.CategoriaObjetivo;
            existente.Prioridade = elemento.Prioridade;
            existente.AtivoNoCenario = elemento.AtivoNoCenario;
            existente.ValorAlvo = elemento.ValorAlvo;
            existente.CapitalInicialAlocado = elemento.CapitalInicialAlocado;
            existente.AporteMensalPlanejado = elemento.AporteMensalPlanejado;
            existente.PrazoMeses = elemento.PrazoMeses;
            existente.MesInicio = elemento.MesInicio;
            existente.ParcelaFinanciamentoPosConquista = elemento.ParcelaFinanciamentoPosConquista;
            existente.PrazoFinanciamentoMeses = elemento.PrazoFinanciamentoMeses;
            existente.EconomiaMensalPosConquista = elemento.EconomiaMensalPosConquista;
            existente.DataAtualizacao = DateTime.UtcNow;

            await _context.SaveChangesAsync();
            return existente;
        }

        public async Task AlternarAtivoElementoAsync(int id)
        {
            var item = await _context.ElementosProjecaoFuturo.FindAsync(id);
            if (item == null) return;
            item.AtivoNoCenario = !item.AtivoNoCenario;
            item.DataAtualizacao = DateTime.UtcNow;
            await _context.SaveChangesAsync();
        }

        public async Task ExcluirElementoAsync(int id)
        {
            var item = await _context.ElementosProjecaoFuturo.FindAsync(id);
            if (item == null) return;
            _context.ElementosProjecaoFuturo.Remove(item);
            await _context.SaveChangesAsync();
        }

        private async Task<ProjecaoConfiguracao> ObterOuCriarConfiguracaoAsync()
        {
            var config = await _context.ProjecaoConfiguracoes.FirstOrDefaultAsync();
            if (config != null) return config;

            config = new ProjecaoConfiguracao();
            _context.ProjecaoConfiguracoes.Add(config);
            await _context.SaveChangesAsync();
            return config;
        }

        private sealed class ResultadoSimulacaoCenario
        {
            public List<(decimal Patrimonio, decimal RendaMes, decimal DespesaMes, decimal FluxoLivre, List<string> Marcos)> Pontos { get; } = new();
            public Dictionary<int, int> MesesConquista { get; } = new();
        }

        private static ResultadoSimulacaoCenario SimularCenario(
            int horizonteMeses,
            decimal patrimonioInicial,
            decimal rendaBaseMes,
            decimal despesaBaseMes,
            decimal taxaMensal,
            List<ElementoProjecaoFuturo> elementosAtivos,
            DateTime dataRef)
        {
            var res = new ResultadoSimulacaoCenario();
            decimal patrimonio = patrimonioInicial;

            var objetivos = elementosAtivos.Where(e => e.Tipo == TipoElementoFuturo.ObjetivoAquisicao).ToList();
            var saldoObjetivo = objetivos.ToDictionary(o => o.Id, o => o.CapitalInicialAlocado);
            var mesConquista = new Dictionary<int, int>();

            for (int t = 1; t <= horizonteMeses; t++)
            {
                decimal rendaMes = rendaBaseMes;
                decimal despesaMes = despesaBaseMes;
                decimal desembolsoConquista = 0m;
                var marcos = new List<string>();

                foreach (var elem in elementosAtivos)
                {
                    switch (elem.Tipo)
                    {
                        case TipoElementoFuturo.ReceitaRecorrenteFutura:
                            if (t >= elem.MesInicio && (elem.PrazoMeses <= 0 || t < elem.MesInicio + elem.PrazoMeses))
                                rendaMes += elem.ValorAlvo;
                            break;

                        case TipoElementoFuturo.DespesaRecorrenteFutura:
                            if (t >= elem.MesInicio && (elem.PrazoMeses <= 0 || t < elem.MesInicio + elem.PrazoMeses))
                                despesaMes += elem.ValorAlvo;
                            break;

                        case TipoElementoFuturo.EventoPontualEntrada:
                            if (t == elem.PrazoMeses)
                            {
                                rendaMes += elem.ValorAlvo;
                                marcos.Add($"+ {elem.Titulo}");
                            }
                            break;

                        case TipoElementoFuturo.EventoPontualSaida:
                            if (t == elem.PrazoMeses)
                            {
                                despesaMes += elem.ValorAlvo;
                                marcos.Add($"- {elem.Titulo}");
                            }
                            break;
                    }
                }

                // Pós-conquista dos objetivos já conquistados em meses anteriores
                foreach (var obj in objetivos)
                {
                    if (mesConquista.TryGetValue(obj.Id, out int mc) && t > mc)
                    {
                        if (obj.EconomiaMensalPosConquista > 0)
                            despesaMes = Math.Max(0m, despesaMes - obj.EconomiaMensalPosConquista);

                        if (obj.ParcelaFinanciamentoPosConquista > 0 &&
                            (obj.PrazoFinanciamentoMeses <= 0 || t <= mc + obj.PrazoFinanciamentoMeses))
                        {
                            despesaMes += obj.ParcelaFinanciamentoPosConquista;
                        }
                    }
                }

                decimal fluxoLivre = rendaMes - despesaMes;

                // Evolução dos objetivos ainda não conquistados
                foreach (var obj in objetivos)
                {
                    if (mesConquista.ContainsKey(obj.Id)) continue;

                    decimal saldoAtual = saldoObjetivo[obj.Id];
                    decimal aporte = t >= obj.MesInicio
                        ? (obj.AporteMensalPlanejado > 0
                            ? obj.AporteMensalPlanejado
                            : Math.Max(0m, fluxoLivre / Math.Max(1, objetivos.Count(o => !mesConquista.ContainsKey(o.Id)))))
                        : 0m;

                    saldoAtual = saldoAtual * (1m + taxaMensal) + aporte;
                    saldoObjetivo[obj.Id] = saldoAtual;

                    if (saldoAtual >= obj.ValorAlvo)
                    {
                        mesConquista[obj.Id] = t;
                        res.MesesConquista[obj.Id] = t;
                        marcos.Add($"★ {obj.Titulo}");

                        // Se for aquisição física/dívida/viagem, o desembolso da entrada/pagamento sai do patrimônio líquido financeiro
                        bool ehMetaFinanceira = obj.CategoriaObjetivo == CategoriaObjetivoFuturo.ReservaEmergencia ||
                                                obj.CategoriaObjetivo == CategoriaObjetivoFuturo.IndependenciaFinanceira;
                        if (!ehMetaFinanceira)
                        {
                            desembolsoConquista += obj.ValorAlvo;
                        }
                    }
                }

                patrimonio = patrimonio * (1m + taxaMensal) + fluxoLivre - desembolsoConquista;
                res.Pontos.Add((Math.Round(patrimonio, 2), Math.Round(rendaMes, 2), Math.Round(despesaMes, 2), Math.Round(fluxoLivre, 2), marcos));
            }

            return res;
        }

        private static decimal CalcularMediaAparada(List<decimal> valores)
        {
            if (valores.Count == 0) return 0m;
            if (valores.Count < 4) return Math.Round(valores.Average(), 2);

            var ordenados = valores.OrderBy(v => v).ToList();
            return Math.Round(ordenados.Skip(1).Take(ordenados.Count - 2).Average(), 2);
        }

        private static decimal CalcularMediaPonderada(List<decimal> valores)
        {
            if (valores.Count == 0) return 0m;
            decimal somaPonderada = 0m;
            decimal somaPesos = 0m;
            for (int i = 0; i < valores.Count; i++)
            {
                decimal peso = i + 1;
                somaPonderada += valores[i] * peso;
                somaPesos += peso;
            }
            return Math.Round(somaPonderada / somaPesos, 2);
        }

        private static decimal CalcularDesvioPadrao(List<decimal> valores)
        {
            if (valores.Count <= 1) return 0m;
            double media = (double)valores.Average();
            double variancia = valores.Sum(v => Math.Pow((double)v - media, 2)) / valores.Count;
            return (decimal)Math.Sqrt(variancia);
        }

        private static decimal CalcularPercentil(List<decimal> valores, decimal percentil)
        {
            if (valores.Count == 0) return 0m;
            var ordenados = valores.OrderBy(v => v).ToList();
            double idx = (ordenados.Count - 1) * (double)percentil;
            int lo = (int)Math.Floor(idx);
            int hi = (int)Math.Ceiling(idx);
            if (lo == hi) return Math.Round(ordenados[lo], 2);
            double frac = idx - lo;
            return Math.Round((decimal)((double)ordenados[lo] * (1 - frac) + (double)ordenados[hi] * frac), 2);
        }

        private static decimal CalcularPmtObjetivo(decimal valorAlvo, decimal capitalInicial, decimal taxaMensal, int prazoMeses)
        {
            if (prazoMeses <= 0) return Math.Max(0m, valorAlvo - capitalInicial);
            if (taxaMensal <= 0m)
                return Math.Max(0m, (valorAlvo - capitalInicial) / prazoMeses);

            double r = (double)taxaMensal;
            double fator = Math.Pow(1.0 + r, prazoMeses);
            double fvInicial = (double)capitalInicial * fator;
            double faltante = (double)valorAlvo - fvInicial;
            if (faltante <= 0) return 0m;

            double pmt = faltante * r / (fator - 1.0);
            return (decimal)pmt;
        }
    }
}
