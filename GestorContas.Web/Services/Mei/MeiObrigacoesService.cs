using System.Globalization;
using GestorContas.Web.Data;
using GestorContas.Web.Models;
using GestorContas.Web.Models.Enums;
using GestorContas.Web.Models.Mei;
using GestorContas.Web.Models.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace GestorContas.Web.Services.Mei
{
    public class MeiObrigacoesService : IMeiObrigacoesService
    {
        private readonly AppDbContext _context;
        private static readonly CultureInfo PtBr = new("pt-BR");

        public MeiObrigacoesService(AppDbContext context)
        {
            _context = context;
        }

        public DateTime CalcularVencimentoDia20(int ano, int mes)
        {
            var data = new DateTime(ano, mes, 20);
            if (data.DayOfWeek == DayOfWeek.Saturday)
                data = data.AddDays(2);
            else if (data.DayOfWeek == DayOfWeek.Sunday)
                data = data.AddDays(1);
            return data;
        }

        public decimal ObterValorPadraoDas2026(TipoAtividadeMei tipo)
        {
            var (inss, icms, iss) = ObterComposicaoDas2026(tipo);
            return inss + icms + iss;
        }

        public (decimal Inss, decimal Icms, decimal Iss) ObterComposicaoDas2026(TipoAtividadeMei tipo)
        {
            // Base salário mínimo 2026: R$ 1.621,00 (5% = R$ 81,05; 12% caminhoneiro = R$ 194,52)
            return tipo switch
            {
                TipoAtividadeMei.ComercioIndustria => (81.05m, 1.00m, 0m),
                TipoAtividadeMei.ComercioEServicos => (81.05m, 1.00m, 5.00m),
                TipoAtividadeMei.Caminhoneiro => (194.52m, 0m, 5.00m),
                _ => (81.05m, 0m, 5.00m)
            };
        }

        public decimal CalcularLimiteAnualAplicavel(MeiConfiguracao config, int ano)
        {
            var limiteBase = config.LimiteAnualFaturamento > 0 ? config.LimiteAnualFaturamento : 81000m;
            if (config.DataAberturaCnpj.HasValue && config.DataAberturaCnpj.Value.Year == ano)
            {
                var mesesAtivos = 13 - config.DataAberturaCnpj.Value.Month;
                return Math.Round((limiteBase / 12m) * mesesAtivos, 2);
            }
            return limiteBase;
        }

        public async Task<MeiConfiguracao> ObterConfiguracaoAsync()
        {
            var config = await _context.MeiConfiguracoes.FirstOrDefaultAsync();
            if (config != null)
                return config;

            config = new MeiConfiguracao
            {
                TipoAtividade = TipoAtividadeMei.Servicos,
                LimiteAnualFaturamento = 81000m,
                ValorPadraoDas = 86.05m,
                PossuiEmpregado = false,
                DataAtualizacao = DateTime.Now
            };
            _context.MeiConfiguracoes.Add(config);
            await _context.SaveChangesAsync();
            return config;
        }

        public async Task SincronizarChecklistPorCodigoAsync(int mes, int ano, string codigoPadrao, bool concluido)
        {
            var item = await _context.MeiChecklistItensMensais
                .FirstOrDefaultAsync(i => i.Mes == mes && i.Ano == ano && i.CodigoPadrao == codigoPadrao);
            if (item != null)
            {
                item.Concluido = concluido;
                item.DataConclusao = concluido ? DateTime.Now : null;
                await _context.SaveChangesAsync();
            }
        }

        public async Task SincronizarDasComExtratoPjAsync(int ano)
        {
            if (ano <= 0) return;

            var config = await ObterConfiguracaoAsync();

            var lancamentosSaidaAno = await _context.Lancamentos
                .AsNoTracking()
                .Include(l => l.Conta)
                .Include(l => l.Categoria)
                .Where(l => l.Tipo == TipoLancamento.Saida && l.Data.Year == ano)
                .OrderBy(l => l.Data)
                .ThenBy(l => l.Id)
                .ToListAsync();

            var pagamentosImpostosPj = lancamentosSaidaAno
                .Where(l => EhLancamentoContaPj(l, config) && EhCategoriaImpostoDas(l, config))
                .ToList();

            if (!pagamentosImpostosPj.Any())
                return;

            var dasExistentes = await _context.MeiDasMensais
                .Where(d => d.AnoCompetencia == ano)
                .ToListAsync();

            var porMes = dasExistentes.ToDictionary(d => d.MesCompetencia);
            var mesesPagos = new HashSet<int>(
                dasExistentes
                    .Where(d => d.Pago && !d.LancamentoOrigemId.HasValue)
                    .Select(d => d.MesCompetencia));

            var (inss, icms, iss) = ObterComposicaoDas2026(config.TipoAtividade);
            var hoje = DateTime.Today;
            var atribuicoes = new Dictionary<int, Lancamento>();
            var naoAtribuidos = new List<Lancamento>();

            // Passagem 1: vínculo direto por competência explícita na descrição (MM/yyyy) ou mês anterior ao pagamento
            foreach (var pag in pagamentosImpostosPj)
            {
                int? compMes = null;
                var match = System.Text.RegularExpressions.Regex.Match(pag.Descricao ?? string.Empty, @"\b(0?[1-9]|1[0-2])/(20\d{2})\b");
                if (match.Success && int.TryParse(match.Groups[1].Value, out var mDesc) && int.TryParse(match.Groups[2].Value, out var aDesc) && aDesc == ano)
                {
                    compMes = mDesc;
                }
                else if (pag.Data.Month >= 2)
                {
                    compMes = pag.Data.Month - 1;
                }

                if (compMes.HasValue && compMes.Value >= 1 && compMes.Value <= 11 && !mesesPagos.Contains(compMes.Value) && !atribuicoes.ContainsKey(compMes.Value))
                {
                    atribuicoes[compMes.Value] = pag;
                    mesesPagos.Add(compMes.Value);
                }
                else
                {
                    naoAtribuidos.Add(pag);
                }
            }

            // Passagem 2: pagamentos excedentes quitam a competência em aberto mais antiga do ano (1..11) até a data atual
            var maxMesAberto = ano < hoje.Year ? 11 : Math.Min(11, Math.Max(0, hoje.Month - (hoje.Day < 20 ? 2 : 1)));
            foreach (var pag in naoAtribuidos)
            {
                var mesAberto = Enumerable.Range(1, maxMesAberto).FirstOrDefault(m => !mesesPagos.Contains(m));
                if (mesAberto <= 0)
                    break;

                atribuicoes[mesAberto] = pag;
                mesesPagos.Add(mesAberto);
            }

            if (!atribuicoes.Any())
                return;

            var checklistDas = await _context.MeiChecklistItensMensais
                .Where(c => (c.Ano == ano || c.Ano == ano + 1) && c.CodigoPadrao == "PAGAMENTO_DAS")
                .ToListAsync();

            bool alterou = false;
            foreach (var (mesComp, pag) in atribuicoes.OrderBy(kv => kv.Key))
            {
                var dtVencMes = new DateTime(ano, mesComp, 1).AddMonths(1);
                var dataVenc = CalcularVencimentoDia20(dtVencMes.Year, dtVencMes.Month);
                var obsAuto = $"Extrato PJ #{pag.Id}: {pag.Descricao} ({pag.Data:dd/MM/yyyy})";

                if (!porMes.TryGetValue(mesComp, out var das))
                {
                    das = new MeiDasMensal
                    {
                        MesCompetencia = mesComp,
                        AnoCompetencia = ano,
                        DataVencimento = dataVenc,
                        ValorInss = inss,
                        ValorIcms = icms,
                        ValorIss = iss,
                        MultaJuros = Math.Max(0m, pag.Valor - (inss + icms + iss)),
                        ValorTotal = pag.Valor,
                        Pago = true,
                        DataPagamento = pag.Data,
                        Observacoes = obsAuto,
                        LancamentoOrigemId = pag.Id,
                        DataAtualizacao = DateTime.Now
                    };
                    _context.MeiDasMensais.Add(das);
                    alterou = true;
                }
                else if (!das.Pago || das.LancamentoOrigemId.HasValue)
                {
                    if (!das.Pago || das.LancamentoOrigemId != pag.Id || das.ValorTotal != pag.Valor || das.DataPagamento != pag.Data || das.Observacoes != obsAuto)
                    {
                        das.ValorTotal = pag.Valor;
                        das.MultaJuros = Math.Max(0m, pag.Valor - (das.ValorInss + das.ValorIcms + das.ValorIss));
                        das.Pago = true;
                        das.DataPagamento = pag.Data;
                        das.Observacoes = obsAuto;
                        das.LancamentoOrigemId = pag.Id;
                        das.DataAtualizacao = DateTime.Now;
                        alterou = true;
                    }
                }

                var itemCheck = checklistDas.FirstOrDefault(c => c.Ano == dtVencMes.Year && c.Mes == dtVencMes.Month);
                if (itemCheck != null && !itemCheck.Concluido)
                {
                    itemCheck.Concluido = true;
                    itemCheck.DataConclusao = pag.Data;
                    alterou = true;
                }
            }

            if (alterou)
                await _context.SaveChangesAsync();
        }

        private static bool EhLancamentoContaPj(Lancamento l, MeiConfiguracao config)
        {
            if (config.ContaPjId.HasValue)
                return l.ContaId == config.ContaPjId.Value;

            return l.Conta != null && l.Conta.Titularidade == TitularidadeConta.PessoaJuridica;
        }

        private static bool EhCategoriaImpostoDas(Lancamento l, MeiConfiguracao config)
        {
            if (config.CategoriaImpostoDasId.HasValue && l.CategoriaId == config.CategoriaImpostoDasId.Value)
                return true;

            return l.Categoria != null && l.Categoria.EhImpostoMei;
        }

        public async Task<PainelMeiPrefeiturasViewModel> ConstruirPainelMeiAsync(int mesFiltro, int anoFiltro)
        {
            var hoje = DateTime.Today;
            var mesCal = mesFiltro > 0 ? mesFiltro : hoje.Month;
            var anoCal = anoFiltro > 0 ? anoFiltro : hoje.Year;
            await SincronizarDasComExtratoPjAsync(anoCal);
            var config = await ObterConfiguracaoAsync();

            // Competência do DAS que vence no mês selecionado (sempre o mês anterior)
            var dataCompDas = new DateTime(anoCal, mesCal, 1).AddMonths(-1);
            var mesCompDas = dataCompDas.Month;
            var anoCompDas = dataCompDas.Year;
            var vencDasNoMes = CalcularVencimentoDia20(anoCal, mesCal);

            // Consultas necessárias em memória para evitar limitações de Sum(decimal) no SQLite
            var prefeiturasDoAno = await _context.Prefeituras.AsNoTracking()
                .Include(p => p.Cliente)
                .Where(p => p.Entrada && p.VencimentoDaParcela.HasValue && p.VencimentoDaParcela.Value.Year == anoCal)
                .ToListAsync();

            var todosFaturamentosMei = await _context.Prefeituras.AsNoTracking()
                .Include(p => p.Cliente)
                .Where(p => !p.Entrada && p.ConsiderarNoFaturamentoMei && p.Cliente != null && p.Cliente.ContabilizarNoMei)
                .ToListAsync();

            var faturamentosMeiDoAno = todosFaturamentosMei
                .Where(p => ObterDataCompetenciaMei(p)?.Year == anoCal)
                .ToList();

            var relatoriosDoAno = await _context.MeiRelatoriosMensais.AsNoTracking()
                .Where(r => r.Ano == anoCal)
                .ToListAsync();

            var relatorioMesAtual = relatoriosDoAno.FirstOrDefault(r => r.Mes == mesCal);
            var relatorioCompAnterior = await _context.MeiRelatoriosMensais.AsNoTracking()
                .FirstOrDefaultAsync(r => r.Ano == anoCompDas && r.Mes == mesCompDas);

            var dasNoMes = await _context.MeiDasMensais.AsNoTracking()
                .FirstOrDefaultAsync(d => d.AnoCompetencia == anoCompDas && d.MesCompetencia == mesCompDas);

            var prefeiturasDoMes = prefeiturasDoAno
                .Where(p => p.VencimentoDaParcela!.Value.Month == mesCal)
                .Concat(faturamentosMeiDoAno.Where(p => ObterDataCompetenciaMei(p)?.Month == mesCal))
                .ToList();

            var recebimentosMeiDoMes = faturamentosMeiDoAno
                .Where(p => ObterDataCompetenciaMei(p)?.Month == mesCal)
                .ToList();

            // Cálculo do teto anual (mês a mês usa o Relatório Mensal se preenchido (>0), senão Recebimentos MEI dos clientes PJ)
            decimal faturamentoPrefeiturasAno = faturamentosMeiDoAno
                .Sum(p => p.Valor ?? 0m);

            decimal faturamentoRelatoriosAno = relatoriosDoAno.Sum(r => r.TotalGeral);

            decimal faturamentoConsideradoTeto = 0m;
            for (int m = 1; m <= 12; m++)
            {
                var relM = relatoriosDoAno.FirstOrDefault(r => r.Mes == m);
                var prefM = faturamentosMeiDoAno
                    .Where(p => ObterDataCompetenciaMei(p)?.Month == m)
                    .Sum(p => p.Valor ?? 0m);
                if (relM != null && relM.TotalGeral > 0)
                    faturamentoConsideradoTeto += relM.TotalGeral;
                else
                    faturamentoConsideradoTeto += prefM;
            }

            var limiteAplicavel = CalcularLimiteAnualAplicavel(config, anoCal);
            var percentualTeto = limiteAplicavel > 0 ? Math.Round(faturamentoConsideradoTeto * 100m / limiteAplicavel, 1) : 0m;
            var saldoRestante = limiteAplicavel - faturamentoConsideradoTeto;

            var nivelAlerta = NivelAlertaTetoMei.Normal;
            if (faturamentoConsideradoTeto > limiteAplicavel * 1.20m)
                nivelAlerta = NivelAlertaTetoMei.DesenquadramentoRetroativo;
            else if (faturamentoConsideradoTeto > limiteAplicavel)
                nivelAlerta = NivelAlertaTetoMei.ExcessoAte20;
            else if (percentualTeto >= 80m)
                nivelAlerta = NivelAlertaTetoMei.Atencao80;

            // Certidões
            var certidoes = await _context.MeiCertidoesRegularidade.AsNoTracking().ToListAsync();
            var certidoesVencidas = certidoes.Count(c => c.DataValidade.HasValue && c.DataValidade.Value.Date < hoje);
            var certidoesVencendo = certidoes.Count(c => c.DataValidade.HasValue && c.DataValidade.Value.Date >= hoje && c.DataValidade.Value.Date <= hoje.AddDays(10));

            // Declaração Anual (DASN-SIMEI do ano anterior)
            var anoDeclPendente = anoCal - 1;
            var declAnterior = await _context.MeiDeclaracoesAnuais.AsNoTracking()
                .FirstOrDefaultAsync(d => d.AnoCalendario == anoDeclPendente);
            var declaracaoPendente = declAnterior == null || !declAnterior.Transmitida;

            // Checklist mensal (garante itens padrão e sincroniza status)
            var checklistItens = await ObterOuCriarChecklistMensalAsync(
                mesCal, anoCal, config, relatorioMesAtual, relatorioCompAnterior,
                dasNoMes, recebimentosMeiDoMes, declAnterior, certidoesVencidas);

            // Montagem do Calendário Mensal
            var semanas = MontarCalendarioMensal(
                mesCal, anoCal, vencDasNoMes, prefeiturasDoMes, certidoes, checklistItens,
                relatorioMesAtual, relatorioCompAnterior, dasNoMes, declAnterior, config);

            return new PainelMeiPrefeiturasViewModel
            {
                MesCalendario = mesCal,
                AnoCalendario = anoCal,
                NomeMesCalendario = PtBr.TextInfo.ToTitleCase(new DateTime(anoCal, mesCal, 1).ToString("MMMM", PtBr)),
                FiltroMesEraTodos = mesFiltro == 0,
                FiltroAnoEraTodos = anoFiltro == 0,
                Configuracao = config,
                AnoReferenciaTeto = anoCal,
                LimiteAnualAplicavel = limiteAplicavel,
                FaturamentoPrefeiturasAno = faturamentoPrefeiturasAno,
                FaturamentoRelatoriosAno = faturamentoRelatoriosAno,
                FaturamentoConsideradoTeto = faturamentoConsideradoTeto,
                PercentualUsoTeto = percentualTeto,
                SaldoRestanteTeto = saldoRestante,
                NivelAlertaTeto = nivelAlerta,
                RelatorioMesAtual = relatorioMesAtual,
                RelatorioCompetenciaAnterior = relatorioCompAnterior,
                DasVencendoNoMes = dasNoMes,
                MesCompetenciaDasNoMes = mesCompDas,
                AnoCompetenciaDasNoMes = anoCompDas,
                DataVencimentoDasNoMes = vencDasNoMes,
                TotalPrefeiturasMeiMes = recebimentosMeiDoMes.Sum(p => p.Valor ?? 0m),
                QtdPrefeiturasMeiMes = recebimentosMeiDoMes.Count,
                QtdNotasEmitidasMes = recebimentosMeiDoMes.Count(p => p.NotaFiscalEmitida),
                QtdRecebidosEfetivosMes = recebimentosMeiDoMes.Count(p => p.RecebidoEfetivamente),
                CertidoesVencidasCount = certidoesVencidas,
                CertidoesVencendoCount = certidoesVencendo,
                DeclaracaoAnualPendente = declaracaoPendente,
                AnoDeclaracaoPendente = anoDeclPendente,
                ItensChecklist = checklistItens,
                SemanasCalendario = semanas
            };
        }

        private async Task<List<ItemChecklistMeiDto>> ObterOuCriarChecklistMensalAsync(
            int mes,
            int ano,
            MeiConfiguracao config,
            MeiRelatorioMensal? relatorioMesAtual,
            MeiRelatorioMensal? relatorioCompAnterior,
            MeiDasMensal? dasVencendoNoMes,
            List<Prefeitura> recebimentosMeiMes,
            MeiDeclaracaoAnual? declAnoAnterior,
            int certidoesVencidas)
        {
            var dataCompAnterior = new DateTime(ano, mes, 1).AddMonths(-1);
            var nomeMesAtual = $"{mes:D2}/{ano}";
            var nomeCompAnt = $"{dataCompAnterior.Month:D2}/{dataCompAnterior.Year}";
            var dia20Util = CalcularVencimentoDia20(ano, mes).Day;

            var existentes = await _context.MeiChecklistItensMensais
                .Where(i => i.Mes == mes && i.Ano == ano)
                .ToListAsync();

            var padroes = new List<MeiChecklistItemMensal>
            {
                new()
                {
                    Mes = mes, Ano = ano, CodigoPadrao = "RELATORIO_RECEITAS_MES",
                    Titulo = $"Apurar Relatório Mensal de Receitas Brutas ({nomeMesAtual})",
                    Descricao = "Consolidar receitas das prefeituras (com/sem NFS-e) conforme Anexo X CGSN 140/2018.",
                    Categoria = CategoriaObrigacaoMei.Faturamento,
                    DiaReferenciaVencimento = DateTime.DaysInMonth(ano, mes)
                },
                new()
                {
                    Mes = mes, Ano = ano, CodigoPadrao = "RELATORIO_COMP_ANTERIOR",
                    Titulo = $"Fechar e Assinar Relatório de Receitas de {nomeCompAnt}",
                    Descricao = "Obrigatório preencher e arquivar até o dia 20 do mês seguinte (guardar por 5 anos).",
                    Categoria = CategoriaObrigacaoMei.Faturamento,
                    DiaReferenciaVencimento = dia20Util
                },
                new()
                {
                    Mes = mes, Ano = ano, CodigoPadrao = "NFSE_PREFEITURAS",
                    Titulo = $"Emitir NFS-e dos Recebimentos das Prefeituras ({nomeMesAtual})",
                    Descricao = "Emissão obrigatória para 100% das prestações de serviço a PJs / Órgãos Públicos.",
                    Categoria = CategoriaObrigacaoMei.NotaFiscal,
                    DiaReferenciaVencimento = 15
                },
                new()
                {
                    Mes = mes, Ano = ano, CodigoPadrao = "PAGAMENTO_DAS",
                    Titulo = $"Pagar Guia DAS-MEI (Competência {nomeCompAnt})",
                    Descricao = $"Vencimento dia {dia20Util:D2}/{mes:D2}/{ano} via PGMEI / PIX. Garante INSS e regularidade.",
                    Categoria = CategoriaObrigacaoMei.Tributaria,
                    DiaReferenciaVencimento = dia20Util
                },
                new()
                {
                    Mes = mes, Ano = ano, CodigoPadrao = "ARQUIVAR_COMPROVANTES",
                    Titulo = "Arquivar NFs de Compras/Despesas e Notas Emitidas",
                    Descricao = "Anexar ao Relatório Mensal e guardar por no mínimo 5 anos.",
                    Categoria = CategoriaObrigacaoMei.Faturamento,
                    DiaReferenciaVencimento = 25
                },
                new()
                {
                    Mes = mes, Ano = ano, CodigoPadrao = "DTE_DET_CAIXA_POSTAL",
                    Titulo = "Conferir Caixa Postal e-CAC (DTE / DTE-SN) e DET Trabalhista",
                    Descricao = "Obrigatório desde 2026 para todo CNPJ. Evita perda de prazo por ciência tácita.",
                    Categoria = CategoriaObrigacaoMei.ComunicacaoEletronica,
                    DiaReferenciaVencimento = 10
                },
                new()
                {
                    Mes = mes, Ano = ano, CodigoPadrao = "REGULARIDADE_CERTIDOES",
                    Titulo = "Validar Certidões Negativas (CNDs / FGTS 30d / CNDT)",
                    Descricao = "Necessárias para liquidação e pagamento nas tesourarias das prefeituras.",
                    Categoria = CategoriaObrigacaoMei.RegularidadeCertidoes,
                    DiaReferenciaVencimento = 5
                }
            };

            if (config.PossuiEmpregado)
            {
                padroes.Add(new MeiChecklistItemMensal
                {
                    Mes = mes, Ano = ano, CodigoPadrao = "ESOCIAL_DAE_EMPREGADO",
                    Titulo = $"Enviar Folha eSocial MEI e Pagar DAE / FGTS Digital ({nomeCompAnt})",
                    Descricao = "Obrigatório para MEI com empregado registrado (vencimento dia 20 / FGTS dia 20).",
                    Categoria = CategoriaObrigacaoMei.Trabalhista,
                    DiaReferenciaVencimento = dia20Util
                });
            }

            if (mes <= 5 || declAnoAnterior == null || !declAnoAnterior.Transmitida)
            {
                padroes.Add(new MeiChecklistItemMensal
                {
                    Mes = mes, Ano = ano, CodigoPadrao = "DASN_SIMEI",
                    Titulo = $"Transmitir Declaração Anual DASN-SIMEI (Ref. {ano - 1})",
                    Descricao = "Obrigatória mesmo sem faturamento. Prazo legal até 31 de Maio.",
                    Categoria = CategoriaObrigacaoMei.DeclaracaoAnual,
                    DiaReferenciaVencimento = mes == 5 ? 31 : 25
                });
            }

            if (mes >= 3 && mes <= 5)
            {
                padroes.Add(new MeiChecklistItemMensal
                {
                    Mes = mes, Ano = ano, CodigoPadrao = "IRPF_TITULAR",
                    Titulo = $"Apurar Lucro Isento vs. Tributável MEI para IRPF ({ano - 1})",
                    Descricao = "Presunção isenta: 32% Serviços / 8% Comércio; excedente depende de contabilidade ou despesas.",
                    Categoria = CategoriaObrigacaoMei.DeclaracaoAnual,
                    DiaReferenciaVencimento = mes == 5 ? 31 : 28
                });
            }

            var adicionou = false;
            foreach (var p in padroes)
            {
                if (!existentes.Any(e => e.CodigoPadrao == p.CodigoPadrao))
                {
                    _context.MeiChecklistItensMensais.Add(p);
                    existentes.Add(p);
                    adicionou = true;
                }
            }

            if (adicionou)
            {
                await _context.SaveChangesAsync();
            }

            // Sincronização automática apenas quando o formulário indica conclusão positiva
            var alterouSync = false;
            foreach (var item in existentes)
            {
                if (item.CodigoPadrao == "RELATORIO_RECEITAS_MES" && relatorioMesAtual?.Status == StatusRelatorioMei.ConcluidoAssinado && !item.Concluido)
                {
                    item.Concluido = true;
                    item.DataConclusao = relatorioMesAtual.DataPreenchimento ?? DateTime.Now;
                    alterouSync = true;
                }
                else if (item.CodigoPadrao == "RELATORIO_COMP_ANTERIOR" && relatorioCompAnterior?.Status == StatusRelatorioMei.ConcluidoAssinado && !item.Concluido)
                {
                    item.Concluido = true;
                    item.DataConclusao = relatorioCompAnterior.DataPreenchimento ?? DateTime.Now;
                    alterouSync = true;
                }
                else if (item.CodigoPadrao == "PAGAMENTO_DAS" && dasVencendoNoMes?.Pago == true && !item.Concluido)
                {
                    item.Concluido = true;
                    item.DataConclusao = dasVencendoNoMes.DataPagamento ?? DateTime.Now;
                    alterouSync = true;
                }
                else if (item.CodigoPadrao == "NFSE_PREFEITURAS" && recebimentosMeiMes.Count > 0 && recebimentosMeiMes.All(r => r.NotaFiscalEmitida) && !item.Concluido)
                {
                    item.Concluido = true;
                    item.DataConclusao = DateTime.Now;
                    alterouSync = true;
                }
                else if (item.CodigoPadrao == "DASN_SIMEI" && declAnoAnterior?.Transmitida == true && !item.Concluido)
                {
                    item.Concluido = true;
                    item.DataConclusao = declAnoAnterior.DataTransmissao ?? DateTime.Now;
                    alterouSync = true;
                }
            }

            if (alterouSync)
            {
                await _context.SaveChangesAsync();
            }

            var diasNoMes = DateTime.DaysInMonth(ano, mes);
            var dtos = new List<ItemChecklistMeiDto>();

            foreach (var item in existentes
                .OrderBy(i => i.Concluido)
                .ThenBy(i => i.DiaReferenciaVencimento ?? 99)
                .ThenBy(i => i.Id))
            {
                DateTime? dataLimite = null;
                if (item.DiaReferenciaVencimento.HasValue && item.DiaReferenciaVencimento.Value > 0)
                {
                    var diaValido = Math.Min(item.DiaReferenciaVencimento.Value, diasNoMes);
                    dataLimite = new DateTime(ano, mes, diaValido);
                }

                var dto = new ItemChecklistMeiDto
                {
                    Id = item.Id,
                    Mes = item.Mes,
                    Ano = item.Ano,
                    CodigoPadrao = item.CodigoPadrao,
                    Titulo = item.Titulo,
                    Descricao = item.Descricao,
                    Categoria = item.Categoria,
                    DiaReferenciaVencimento = item.DiaReferenciaVencimento,
                    DataLimiteCalculada = dataLimite,
                    Concluido = item.Concluido,
                    DataConclusao = item.DataConclusao,
                    Personalizado = item.Personalizado,
                    Observacao = item.Observacao
                };

                // Atalhos para os formulários correspondentes
                switch (item.CodigoPadrao)
                {
                    case "RELATORIO_RECEITAS_MES":
                        dto.AcaoModalUrl = $"/Mei/RelatorioMei?mes={mes}&ano={ano}";
                        dto.AcaoModalTitulo = $"Relatório Mensal de Receitas Brutas - {nomeMesAtual}";
                        dto.AcaoModalTamanho = "modal-xl";
                        dto.TextoStatusAutomatico = relatorioMesAtual == null ? "Não preenchido" : (relatorioMesAtual.Status == StatusRelatorioMei.ConcluidoAssinado ? "Assinado" : "Rascunho");
                        break;
                    case "RELATORIO_COMP_ANTERIOR":
                        dto.AcaoModalUrl = $"/Mei/RelatorioMei?mes={dataCompAnterior.Month}&ano={dataCompAnterior.Year}";
                        dto.AcaoModalTitulo = $"Relatório Mensal de Receitas Brutas - {nomeCompAnt}";
                        dto.AcaoModalTamanho = "modal-xl";
                        dto.TextoStatusAutomatico = relatorioCompAnterior == null ? "Não preenchido" : (relatorioCompAnterior.Status == StatusRelatorioMei.ConcluidoAssinado ? "Assinado" : "Rascunho");
                        break;
                    case "NFSE_PREFEITURAS":
                        dto.AcaoModalUrl = $"/Mei/NotasFiscaisMes?mes={mes}&ano={ano}";
                        dto.AcaoModalTitulo = $"Controle de NFS-e e Recebimentos - {nomeMesAtual}";
                        dto.AcaoModalTamanho = "modal-xl";
                        dto.TextoStatusAutomatico = recebimentosMeiMes.Count == 0
                            ? "Sem recebimentos MEI no mês"
                            : $"{recebimentosMeiMes.Count(r => r.NotaFiscalEmitida)}/{recebimentosMeiMes.Count} NFS-e emitida(s)";
                        break;
                    case "PAGAMENTO_DAS":
                        dto.AcaoModalUrl = $"/Mei/DasMei?mesCompetencia={dataCompAnterior.Month}&anoCompetencia={dataCompAnterior.Year}";
                        dto.AcaoModalTitulo = $"Guia Mensal DAS-MEI - Comp. {nomeCompAnt}";
                        dto.AcaoModalTamanho = "modal-lg";
                        dto.TextoStatusAutomatico = dasVencendoNoMes?.Pago == true ? "DAS Pago" : "Em aberto";
                        break;
                    case "ARQUIVAR_COMPROVANTES":
                        dto.AcaoModalUrl = $"/Mei/RelatorioMei?mes={mes}&ano={ano}";
                        dto.AcaoModalTitulo = $"Relatório e Comprovantes - {nomeMesAtual}";
                        dto.AcaoModalTamanho = "modal-xl";
                        break;
                    case "DTE_DET_CAIXA_POSTAL":
                        dto.LinkExterno = "https://cav.receita.fazenda.gov.br/";
                        break;
                    case "REGULARIDADE_CERTIDOES":
                        dto.AcaoModalUrl = "/Mei/CertidoesMei";
                        dto.AcaoModalTitulo = "Certidões Negativas e Regularidade Fiscal MEI";
                        dto.AcaoModalTamanho = "modal-xl";
                        dto.TextoStatusAutomatico = certidoesVencidas > 0 ? $"{certidoesVencidas} vencida(s)" : "Em dia";
                        break;
                    case "ESOCIAL_DAE_EMPREGADO":
                        dto.LinkExterno = "https://login.esocial.gov.br/";
                        break;
                    case "DASN_SIMEI":
                    case "IRPF_TITULAR":
                        dto.AcaoModalUrl = $"/Mei/DeclaracaoAnualMei?anoCalendario={ano - 1}";
                        dto.AcaoModalTitulo = $"Declaração Anual DASN-SIMEI ({ano - 1})";
                        dto.AcaoModalTamanho = "modal-xl";
                        dto.TextoStatusAutomatico = declAnoAnterior?.Transmitida == true ? $"Transmitida (Recibo {declAnoAnterior.NumeroRecibo})" : "Pendente de transmissão";
                        break;
                }

                dtos.Add(dto);
            }

            return dtos;
        }

        private List<List<DiaCalendarioMeiDto>> MontarCalendarioMensal(
            int mes,
            int ano,
            DateTime vencDasNoMes,
            List<Prefeitura> prefeiturasDoMes,
            List<MeiCertidaoRegularidade> certidoes,
            List<ItemChecklistMeiDto> checklist,
            MeiRelatorioMensal? relatorioMesAtual,
            MeiRelatorioMensal? relatorioCompAnterior,
            MeiDasMensal? dasNoMes,
            MeiDeclaracaoAnual? declAnterior,
            MeiConfiguracao config)
        {
            var primeiroDia = new DateTime(ano, mes, 1);
            var inicioGrade = primeiroDia.AddDays(-(int)primeiroDia.DayOfWeek);
            var diasNoMes = DateTime.DaysInMonth(ano, mes);
            var ultimoDia = new DateTime(ano, mes, diasNoMes);
            var fimGrade = ultimoDia.AddDays(6 - (int)ultimoDia.DayOfWeek);

            var dataCompDas = primeiroDia.AddMonths(-1);
            var semanas = new List<List<DiaCalendarioMeiDto>>();
            var cursor = inicioGrade;

            while (cursor <= fimGrade)
            {
                var semana = new List<DiaCalendarioMeiDto>();
                for (int d = 0; d < 7; d++)
                {
                    var diaDto = new DiaCalendarioMeiDto
                    {
                        Data = cursor,
                        PertenceAoMes = cursor.Month == mes && cursor.Year == ano,
                        EhHoje = cursor.Date == DateTime.Today,
                        EhFimDeSemana = cursor.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday
                    };

                    if (diaDto.PertenceAoMes)
                    {
                        // 1. Recebimentos e Pagamentos de Prefeituras/MEI no dia
                        var entradasDia = prefeiturasDoMes
                            .Where(p => p.Entrada && p.VencimentoDaParcela.HasValue && p.VencimentoDaParcela.Value.Date == cursor.Date)
                            .ToList();
                        if (entradasDia.Any())
                        {
                            var totalEnt = entradasDia.Sum(r => r.Valor ?? 0m);
                            diaDto.Eventos.Add(new EventoCalendarioMeiDto
                            {
                                Tipo = "Recebimento",
                                Titulo = entradasDia.Count == 1 ? (entradasDia[0].Descricao ?? "Recebimento") : $"{entradasDia.Count} Recebimentos",
                                Subtitulo = $"{totalEnt.ToString("C", PtBr)}",
                                CorBadge = "info",
                                Icone = "bi-cash-coin",
                                Concluido = true
                            });
                        }

                        var saidasDia = prefeiturasDoMes
                            .Where(p => EhFaturamentoMeiCliente(p) && ObterDataCompetenciaMei(p)?.Date == cursor.Date)
                            .ToList();
                        if (saidasDia.Any())
                        {
                            var totalSaida = saidasDia.Sum(r => r.Valor ?? 0m);
                            var pendentesNf = saidasDia.Count(r => !r.NotaFiscalEmitida && string.IsNullOrWhiteSpace(r.ArquivoNotaFiscal));
                            diaDto.Eventos.Add(new EventoCalendarioMeiDto
                            {
                                Tipo = "Pagamento",
                                Titulo = saidasDia.Count == 1 ? (saidasDia[0].Descricao ?? "Faturamento MEI") : $"{saidasDia.Count} Faturamentos MEI",
                                Subtitulo = $"{totalSaida.ToString("C", PtBr)}" + (pendentesNf > 0 ? $" • {pendentesNf} sem NFS-e" : " • NFS-e OK"),
                                CorBadge = pendentesNf > 0 ? "warning" : "success",
                                Icone = "bi-receipt",
                                Concluido = pendentesNf == 0,
                                AcaoModalUrl = $"/Mei/NotasFiscaisMes?mes={mes}&ano={ano}",
                                AcaoModalTitulo = $"Controle de NFS-e (CNPJ/MEI) - {mes:D2}/{ano}",
                                AcaoModalTamanho = "modal-xl"
                            });
                        }

                        // 2. Marcos Fiscais MEI
                        if (cursor.Day == 10)
                        {
                            var itemDte = checklist.FirstOrDefault(i => i.CodigoPadrao == "DTE_DET_CAIXA_POSTAL");
                            diaDto.Eventos.Add(new EventoCalendarioMeiDto
                            {
                                Tipo = "ObrigacaoMei",
                                Titulo = "Conferir DTE / DET",
                                Subtitulo = "Caixa Postal e-CAC e Trabalhista",
                                CorBadge = itemDte?.Concluido == true ? "success" : "info",
                                Icone = "bi-envelope-check",
                                Concluido = itemDte?.Concluido == true
                            });
                        }

                        if (cursor.Date == vencDasNoMes.Date)
                        {
                            var pago = dasNoMes?.Pago == true;
                            var valorDas = dasNoMes?.ValorTotal ?? config.ValorPadraoDas;
                            diaDto.Eventos.Add(new EventoCalendarioMeiDto
                            {
                                Tipo = "ObrigacaoMei",
                                Titulo = $"Venc. DAS ({dataCompDas.Month:D2}/{dataCompDas.Year})",
                                Subtitulo = $"{valorDas.ToString("C", PtBr)} • {(pago ? "Pago" : "Pendente")}",
                                CorBadge = pago ? "success" : (cursor.Date < DateTime.Today ? "danger" : "primary"),
                                Icone = "bi-receipt-cutoff",
                                Concluido = pago,
                                AcaoModalUrl = $"/Mei/DasMei?mesCompetencia={dataCompDas.Month}&anoCompetencia={dataCompDas.Year}",
                                AcaoModalTitulo = $"Guia Mensal DAS-MEI - Comp. {dataCompDas.Month:D2}/{dataCompDas.Year}",
                                AcaoModalTamanho = "modal-lg"
                            });

                            var relAntFechado = relatorioCompAnterior?.Status == StatusRelatorioMei.ConcluidoAssinado;
                            diaDto.Eventos.Add(new EventoCalendarioMeiDto
                            {
                                Tipo = "ObrigacaoMei",
                                Titulo = $"Prazo Relatório {dataCompDas.Month:D2}/{dataCompDas.Year}",
                                Subtitulo = relAntFechado ? "Assinado e arquivado" : "Preencher/Assinar Anexo X",
                                CorBadge = relAntFechado ? "success" : (cursor.Date < DateTime.Today ? "danger" : "warning"),
                                Icone = "bi-file-earmark-spreadsheet",
                                Concluido = relAntFechado,
                                AcaoModalUrl = $"/Mei/RelatorioMei?mes={dataCompDas.Month}&ano={dataCompDas.Year}",
                                AcaoModalTitulo = $"Relatório Mensal de Receitas Brutas - {dataCompDas.Month:D2}/{dataCompDas.Year}",
                                AcaoModalTamanho = "modal-xl"
                            });
                        }

                        if (cursor.Day == diasNoMes)
                        {
                            var relAtualOk = relatorioMesAtual?.Status == StatusRelatorioMei.ConcluidoAssinado;
                            diaDto.Eventos.Add(new EventoCalendarioMeiDto
                            {
                                Tipo = "ObrigacaoMei",
                                Titulo = $"Fechar Faturamento {mes:D2}/{ano}",
                                Subtitulo = relAtualOk ? "Relatório Concluído" : "Apurar Receitas do Mês",
                                CorBadge = relAtualOk ? "success" : "primary",
                                Icone = "bi-journal-check",
                                Concluido = relAtualOk,
                                AcaoModalUrl = $"/Mei/RelatorioMei?mes={mes}&ano={ano}",
                                AcaoModalTitulo = $"Relatório Mensal de Receitas Brutas - {mes:D2}/{ano}",
                                AcaoModalTamanho = "modal-xl"
                            });

                            if (mes == 5)
                            {
                                var dasnOk = declAnterior?.Transmitida == true;
                                diaDto.Eventos.Add(new EventoCalendarioMeiDto
                                {
                                    Tipo = "ObrigacaoMei",
                                    Titulo = $"Prazo Final DASN-SIMEI {ano - 1}",
                                    Subtitulo = dasnOk ? "Transmitida" : "Entrega obrigatória até 31/05",
                                    CorBadge = dasnOk ? "success" : "danger",
                                    Icone = "bi-send-check",
                                    Concluido = dasnOk,
                                    AcaoModalUrl = $"/Mei/DeclaracaoAnualMei?anoCalendario={ano - 1}",
                                    AcaoModalTitulo = $"Declaração Anual DASN-SIMEI ({ano - 1})",
                                    AcaoModalTamanho = "modal-xl"
                                });
                            }
                        }

                        // 3. Certidões vencendo no dia
                        foreach (var cert in certidoes.Where(c => c.DataValidade.HasValue && c.DataValidade.Value.Date == cursor.Date))
                        {
                            diaDto.Eventos.Add(new EventoCalendarioMeiDto
                            {
                                Tipo = "Certidao",
                                Titulo = $"Vence {cert.TipoDocumento.Split(' ')[0]}",
                                Subtitulo = cert.TipoDocumento,
                                CorBadge = cursor.Date < DateTime.Today ? "danger" : "warning",
                                Icone = "bi-shield-exclamation",
                                Concluido = false,
                                AcaoModalUrl = "/Mei/CertidoesMei",
                                AcaoModalTitulo = "Certidões Negativas e Regularidade Fiscal MEI",
                                AcaoModalTamanho = "modal-xl"
                            });
                        }

                        // 4. Itens personalizados do checklist com dia definido
                        foreach (var custom in checklist.Where(c => c.Personalizado && c.DiaReferenciaVencimento == cursor.Day))
                        {
                            diaDto.Eventos.Add(new EventoCalendarioMeiDto
                            {
                                Tipo = "Personalizado",
                                Titulo = custom.Titulo,
                                Subtitulo = custom.Concluido ? "Concluído" : "Tarefa personalizada",
                                CorBadge = custom.Concluido ? "success" : "secondary",
                                Icone = "bi-check2-square",
                                Concluido = custom.Concluido
                            });
                        }
                    }

                    semana.Add(diaDto);
                    cursor = cursor.AddDays(1);
                }
                semanas.Add(semana);
            }

            return semanas;
        }

        public async Task<RelatorioMeiFormViewModel> ObterFormularioRelatorioAsync(int mes, int ano)
        {
            var config = await ObterConfiguracaoAsync();
            var relatorio = await _context.MeiRelatoriosMensais
                .FirstOrDefaultAsync(r => r.Mes == mes && r.Ano == ano);

            var regsMei = await _context.Prefeituras.AsNoTracking()
                .Include(p => p.Cliente)
                .Where(p => !p.Entrada && p.ConsiderarNoFaturamentoMei && p.Cliente != null && p.Cliente.ContabilizarNoMei)
                .ToListAsync();

            var recebimentosMei = regsMei
                .Where(p =>
                {
                    var dt = ObterDataCompetenciaMei(p);
                    return dt.HasValue && dt.Value.Year == ano && dt.Value.Month == mes;
                })
                .OrderBy(ObterDataCompetenciaMei)
                .ToList();

            static bool TemNota(Prefeitura p) => p.NotaFiscalEmitida || !string.IsNullOrWhiteSpace(p.ArquivoNotaFiscal);
            var totalComNota = recebimentosMei.Where(TemNota).Sum(p => p.Valor ?? 0m);
            var totalSemNota = recebimentosMei.Where(p => !TemNota(p)).Sum(p => p.Valor ?? 0m);

            var despesasPjMesBruto = await _context.Lancamentos.AsNoTracking()
                .Include(l => l.Conta)
                .Include(l => l.Categoria)
                .Where(l => l.Tipo == TipoLancamento.Saida
                            && !l.EhRetiradaLucro
                            && l.Data.Year == ano
                            && l.Data.Month == mes
                            && (l.Categoria == null || !l.Categoria.ParaTransferencia))
                .OrderBy(l => l.Data)
                .ThenBy(l => l.Id)
                .ToListAsync();

            var despesasPjLista = despesasPjMesBruto
                .Where(l => EhLancamentoContaPj(l, config))
                .ToList();

            var despesasPjMes = despesasPjLista.Sum(l => l.Valor);

            if (relatorio == null)
            {
                relatorio = new MeiRelatorioMensal
                {
                    Mes = mes,
                    Ano = ano,
                    ServicosComNota = totalComNota,
                    ServicosSemNota = totalSemNota,
                    TotalDespesasComprovadasMes = despesasPjMes,
                    NotasVendasServicosAnexadas = totalComNota > 0 && totalSemNota == 0,
                    LocalAssinatura = config.MunicipioUf,
                    DataPreenchimento = DateTime.Today,
                    Status = StatusRelatorioMei.Rascunho
                };
            }
            else if (relatorio.Status == StatusRelatorioMei.Rascunho && relatorio.TotalGeral == 0m && (totalComNota + totalSemNota) > 0m)
            {
                relatorio.ServicosComNota = totalComNota;
                relatorio.ServicosSemNota = totalSemNota;
                if (relatorio.TotalDespesasComprovadasMes == 0m)
                    relatorio.TotalDespesasComprovadasMes = despesasPjMes;
                relatorio.NotasVendasServicosAnexadas = totalComNota > 0 && totalSemNota == 0;
            }

            return new RelatorioMeiFormViewModel
            {
                Relatorio = relatorio,
                Configuracao = config,
                NomeMes = PtBr.TextInfo.ToTitleCase(new DateTime(ano, mes, 1).ToString("MMMM", PtBr)),
                TotalPrefeiturasComNota = totalComNota,
                TotalPrefeiturasSemNota = totalSemNota,
                TotalPrefeiturasMei = totalComNota + totalSemNota,
                TotalPagamentosPrefeiturasMes = despesasPjMes,
                QtdRecebimentosMei = recebimentosMei.Count,
                QtdNotasEmitidas = recebimentosMei.Count(TemNota),
                RecebimentosDoMes = recebimentosMei,
                DespesasPjDoMes = despesasPjLista
            };
        }

        public async Task<RelatorioMeiImprimirViewModel> ObterDadosImpressaoRelatorioAsync(int mes, int ano)
        {
            var formVm = await ObterFormularioRelatorioAsync(mes, ano);
            return new RelatorioMeiImprimirViewModel
            {
                Relatorio = formVm.Relatorio,
                Configuracao = formVm.Configuracao,
                NomeMes = formVm.NomeMes,
                RecebimentosDoMes = formVm.RecebimentosDoMes
            };
        }

        public async Task<MeiDasMensal> ObterOuCriarDasAsync(int mesCompetencia, int anoCompetencia)
        {
            await SincronizarDasComExtratoPjAsync(anoCompetencia);
            var existente = await _context.MeiDasMensais
                .FirstOrDefaultAsync(d => d.MesCompetencia == mesCompetencia && d.AnoCompetencia == anoCompetencia);
            if (existente != null)
                return existente;

            var config = await ObterConfiguracaoAsync();
            var (inss, icms, iss) = ObterComposicaoDas2026(config.TipoAtividade);
            var dataVenc = CalcularVencimentoDia20(
                new DateTime(anoCompetencia, mesCompetencia, 1).AddMonths(1).Year,
                new DateTime(anoCompetencia, mesCompetencia, 1).AddMonths(1).Month);

            return new MeiDasMensal
            {
                MesCompetencia = mesCompetencia,
                AnoCompetencia = anoCompetencia,
                DataVencimento = dataVenc,
                ValorInss = inss,
                ValorIcms = icms,
                ValorIss = iss,
                MultaJuros = 0m,
                ValorTotal = inss + icms + iss,
                Pago = false
            };
        }

        private static readonly System.Text.RegularExpressions.Regex RegexDataDescricao =
            new(@"\b(\d{2})[/\-](\d{2})[/\-](20\d{2})\b", System.Text.RegularExpressions.RegexOptions.Compiled);

        public static bool EhFaturamentoMeiCliente(Prefeitura p) =>
            !p.Entrada && p.ConsiderarNoFaturamentoMei && p.Cliente != null && p.Cliente.ContabilizarNoMei;

        public static DateTime? ObterDataCompetenciaMei(Prefeitura p)
        {
            if (p.DataRecebimentoEfetivo.HasValue)
                return p.DataRecebimentoEfetivo.Value;

            if (p.DataEmissaoNota.HasValue)
                return p.DataEmissaoNota.Value;

            if (!string.IsNullOrWhiteSpace(p.Descricao))
            {
                var m = RegexDataDescricao.Match(p.Descricao);
                if (m.Success
                    && int.TryParse(m.Groups[1].Value, out var d)
                    && int.TryParse(m.Groups[2].Value, out var mes)
                    && int.TryParse(m.Groups[3].Value, out var ano)
                    && d >= 1 && d <= 31 && mes >= 1 && mes <= 12)
                {
                    try { return new DateTime(ano, mes, d); } catch { }
                }
            }

            if (p.Data.HasValue && p.VencimentoDaParcela.HasValue
                && p.VencimentoDaParcela.Value.Day == 1
                && p.Data.Value.TimeOfDay != TimeSpan.Zero
                && p.Data.Value.Date > p.VencimentoDaParcela.Value.Date.AddDays(25))
            {
                return p.Data.Value;
            }

            return p.VencimentoDaParcela ?? p.Data;
        }

        public async Task<NotasFiscaisMesViewModel> ObterNotasFiscaisMesAsync(int mes, int ano)
        {
            var registrosMei = await _context.Prefeituras.AsNoTracking()
                .Include(p => p.Cliente)
                .Where(p => !p.Entrada && p.Cliente != null && p.Cliente.ContabilizarNoMei)
                .ToListAsync();

            var recebimentos = registrosMei
                .Where(p =>
                {
                    var dt = ObterDataCompetenciaMei(p);
                    return dt.HasValue && dt.Value.Year == ano && dt.Value.Month == mes;
                })
                .OrderBy(ObterDataCompetenciaMei)
                .ThenBy(p => p.Descricao)
                .ToList();

            return new NotasFiscaisMesViewModel
            {
                Mes = mes,
                Ano = ano,
                NomeMes = PtBr.TextInfo.ToTitleCase(new DateTime(ano, mes, 1).ToString("MMMM", PtBr)),
                Itens = recebimentos.Select(p => new ItemNotaFiscalPrefeituraInput
                {
                    Id = p.Id,
                    Descricao = p.Descricao,
                    Valor = p.Valor ?? 0m,
                    VencimentoDaParcela = ObterDataCompetenciaMei(p),
                    ConsiderarNoFaturamentoMei = p.ConsiderarNoFaturamentoMei,
                    NotaFiscalEmitida = p.NotaFiscalEmitida,
                    NumeroNotaFiscal = p.NumeroNotaFiscal,
                    DataEmissaoNota = p.DataEmissaoNota,
                    RecebidoEfetivamente = p.RecebidoEfetivamente,
                    DataRecebimentoEfetivo = p.DataRecebimentoEfetivo,
                    ArquivoNotaFiscal = p.ArquivoNotaFiscal
                }).ToList()
            };
        }

        public async Task<DeclaracaoAnualMeiFormViewModel> ObterFormularioDeclaracaoAnualAsync(int anoCalendario)
        {
            var config = await ObterConfiguracaoAsync();
            var relatorios = await _context.MeiRelatoriosMensais.AsNoTracking()
                .Where(r => r.Ano == anoCalendario)
                .ToListAsync();

            var todosMei = await _context.Prefeituras.AsNoTracking()
                .Include(p => p.Cliente)
                .Where(p => !p.Entrada && p.ConsiderarNoFaturamentoMei && p.Cliente != null && p.Cliente.ContabilizarNoMei)
                .ToListAsync();

            var prefeituras = todosMei
                .Where(p => ObterDataCompetenciaMei(p)?.Year == anoCalendario)
                .ToList();

            decimal recComercioInd = relatorios.Sum(r => r.TotalComercio + r.TotalIndustria);
            decimal recServicos = 0m;
            for (int m = 1; m <= 12; m++)
            {
                var rel = relatorios.FirstOrDefault(r => r.Mes == m);
                var prefM = prefeituras.Where(p => ObterDataCompetenciaMei(p)?.Month == m).Sum(p => p.Valor ?? 0m);
                recServicos += (rel != null && rel.TotalServicos > 0) ? rel.TotalServicos : prefM;
            }

            var despAno = relatorios.Sum(r => r.TotalDespesasComprovadasMes);
            var existente = await _context.MeiDeclaracoesAnuais
                .FirstOrDefaultAsync(d => d.AnoCalendario == anoCalendario);

            if (existente == null)
            {
                existente = new MeiDeclaracaoAnual
                {
                    AnoCalendario = anoCalendario,
                    ReceitaComercioIndustria = recComercioInd,
                    ReceitaServicos = recServicos,
                    ReceitaTotal = recComercioInd + recServicos,
                    DespesasComprovadasAno = despAno,
                    TeveEmpregado = config.PossuiEmpregado
                };
            }

            var parcelaIsenta = Math.Round((existente.ReceitaComercioIndustria * 0.08m) + (existente.ReceitaServicos * 0.32m), 2);
            var lucroLiquido = Math.Max(0m, existente.ReceitaTotal - existente.DespesasComprovadasAno);
            var tributavel = Math.Max(0m, lucroLiquido - parcelaIsenta);

            return new DeclaracaoAnualMeiFormViewModel
            {
                Declaracao = existente,
                Configuracao = config,
                ReceitaSugeridaComercioIndustria = recComercioInd,
                ReceitaSugeridaServicos = recServicos,
                ReceitaSugeridaPrefeituras = prefeituras.Sum(p => p.Valor ?? 0m),
                DespesasSugeridasAno = despAno,
                QtdRelatoriosConcluidos = relatorios.Count(r => r.Status == StatusRelatorioMei.ConcluidoAssinado),
                LimiteAnualAplicavel = CalcularLimiteAnualAplicavel(config, anoCalendario),
                ParcelaIsentaIrpf = parcelaIsenta,
                LucroTributavelIrpf = tributavel
            };
        }

        public async Task<ResumoAnualMeiViewModel> ObterResumoAnualAsync(int ano)
        {
            var config = await ObterConfiguracaoAsync();
            var todosMei = await _context.Prefeituras.AsNoTracking()
                .Include(p => p.Cliente)
                .Where(p => !p.Entrada && p.ConsiderarNoFaturamentoMei && p.Cliente != null && p.Cliente.ContabilizarNoMei)
                .ToListAsync();
            var prefeituras = todosMei
                .Where(p => ObterDataCompetenciaMei(p)?.Year == ano)
                .ToList();
            var despesasPjAnoBruto = await _context.Lancamentos.AsNoTracking()
                .Include(l => l.Conta)
                .Include(l => l.Categoria)
                .Where(l => l.Tipo == TipoLancamento.Saida
                            && !l.EhRetiradaLucro
                            && l.Data.Year == ano
                            && (l.Categoria == null || !l.Categoria.ParaTransferencia))
                .OrderBy(l => l.Data)
                .ThenBy(l => l.Id)
                .ToListAsync();
            var despesasPjAno = despesasPjAnoBruto
                .Where(l => EhLancamentoContaPj(l, config))
                .ToList();
            var relatorios = await _context.MeiRelatoriosMensais.AsNoTracking()
                .Where(r => r.Ano == ano)
                .ToListAsync();
            await SincronizarDasComExtratoPjAsync(ano);
            var dasList = await _context.MeiDasMensais.AsNoTracking()
                .Where(d => d.AnoCompetencia == ano)
                .ToListAsync();
            var decl = await _context.MeiDeclaracoesAnuais.AsNoTracking()
                .FirstOrDefaultAsync(d => d.AnoCalendario == ano);

            var linhas = new List<LinhaResumoMensalMeiDto>();
            decimal totalConsolidado = 0m;
            decimal totalComercioInd = 0m;
            decimal totalServicos = 0m;

            for (int m = 1; m <= 12; m++)
            {
                var prefM = prefeituras
                    .Where(p => ObterDataCompetenciaMei(p)?.Month == m)
                    .OrderBy(ObterDataCompetenciaMei)
                    .ToList();
                var despM = despesasPjAno.Where(l => l.Data.Month == m).ToList();
                var somaPrefM = prefM.Sum(p => p.Valor ?? 0m);
                var somaDespM = despM.Sum(l => l.Valor);
                var relM = relatorios.FirstOrDefault(r => r.Mes == m);
                var dasM = dasList.FirstOrDefault(d => d.MesCompetencia == m);

                var srvSemNotaM = relM != null
                    ? relM.ServicosSemNota
                    : prefM.Where(p => !p.NotaFiscalEmitida && string.IsNullOrWhiteSpace(p.ArquivoNotaFiscal)).Sum(p => p.Valor ?? 0m);
                var srvComNotaM = relM != null
                    ? relM.ServicosComNota
                    : prefM.Where(p => p.NotaFiscalEmitida || !string.IsNullOrWhiteSpace(p.ArquivoNotaFiscal)).Sum(p => p.Valor ?? 0m);

                if (relM != null && relM.TotalGeral > 0)
                {
                    totalConsolidado += relM.TotalGeral;
                    totalComercioInd += relM.TotalComercio + relM.TotalIndustria;
                    totalServicos += relM.TotalServicos;
                }
                else
                {
                    totalConsolidado += somaPrefM;
                    totalServicos += somaPrefM;
                }

                linhas.Add(new LinhaResumoMensalMeiDto
                {
                    Mes = m,
                    NomeMes = PtBr.TextInfo.ToTitleCase(new DateTime(ano, m, 1).ToString("MMMM", PtBr)),
                    RecebimentosPrefeiturasMei = somaPrefM,
                    QtdNotasEmitidas = prefM.Count(p => p.NotaFiscalEmitida || !string.IsNullOrWhiteSpace(p.ArquivoNotaFiscal)),
                    QtdRecebimentosMei = prefM.Count,
                    ServicosSemNota = srvSemNotaM,
                    ServicosComNota = srvComNotaM,
                    TotalRelatorioMensal = relM?.TotalGeral,
                    StatusRelatorio = relM?.Status,
                    DespesasComprovadas = relM != null ? relM.TotalDespesasComprovadasMes : somaDespM,
                    DasPago = dasM?.Pago,
                    ValorDas = dasM?.ValorTotal,
                    ReceitasDoMes = prefM,
                    DespesasDoMes = despM
                });
            }

            var totalDespesas = relatorios.Sum(r => r.TotalDespesasComprovadasMes);
            var totalImpostosPjExtrato = despesasPjAno
                .Where(l => EhCategoriaImpostoDas(l, config))
                .Sum(l => l.Valor);
            var parcelaIsenta = Math.Round((totalComercioInd * 0.08m) + (totalServicos * 0.32m), 2);
            var lucroLiquido = Math.Max(0m, totalConsolidado - totalDespesas);
            var tributavel = Math.Max(0m, lucroLiquido - parcelaIsenta);

            return new ResumoAnualMeiViewModel
            {
                Ano = ano,
                Configuracao = config,
                LimiteAnualAplicavel = CalcularLimiteAnualAplicavel(config, ano),
                TotalPrefeiturasAno = prefeituras.Sum(p => p.Valor ?? 0m),
                TotalRelatoriosAno = relatorios.Sum(r => r.TotalGeral),
                TotalServicosSemNotaAno = linhas.Sum(l => l.ServicosSemNota),
                TotalServicosComNotaAno = linhas.Sum(l => l.ServicosComNota),
                TotalConsolidadoTeto = totalConsolidado,
                TotalDespesasAno = totalDespesas,
                TotalDasPagoAno = Math.Max(totalImpostosPjExtrato, dasList.Where(d => d.Pago).Sum(d => d.ValorTotal)),
                ParcelaIsentaIrpf = parcelaIsenta,
                LucroLiquidoContabil = lucroLiquido,
                ParcelaTributavelIrpf = tributavel,
                DeclaracaoAnual = decl,
                Meses = linhas
            };
        }
    }
}
