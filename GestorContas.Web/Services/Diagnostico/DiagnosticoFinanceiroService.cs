using GestorContas.Web.Data;
using GestorContas.Web.Models.Enums;
using GestorContas.Web.Services.Conciliacao;
using GestorContas.Web.Services.Diagnostico.Dtos;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace GestorContas.Web.Services.Diagnostico
{
    public class DiagnosticoFinanceiroService : IDiagnosticoFinanceiroService
    {
        private readonly AppDbContext _context;

        public DiagnosticoFinanceiroService(AppDbContext context)
        {
            _context = context;
        }

        public async Task<DiagnosticoFinanceiroDto> GerarDiagnosticoCompletoAsync()
        {
            var diagnostico = new DiagnosticoFinanceiroDto();

            var contas = await _context.Contas
                .Include(c => c.Lancamentos!)
                    .ThenInclude(l => l.Categoria)
                .Where(c => c.ConsiderarNoDiagnostico)
                .ToListAsync();

            var todosLancamentos = await _context.Lancamentos
                .Include(l => l.Categoria)
                .Include(l => l.Conta)
                .Where(l => l.Conta.ConsiderarNoDiagnostico)
                .OrderBy(l => l.Data)
                .ThenBy(l => l.Id)
                .ToListAsync();

            // 1. Diagnóstico por Conta
            decimal saldoTotalAcumulado = 0;
            decimal saldoInicialTotal = 0;

            foreach (var conta in contas)
            {
                var entradasNormal = conta.Lancamentos?
                    .Where(l => l.Tipo == TipoLancamento.Entrada && l.Categoria?.ParaTransferencia == false)
                    .Sum(l => l.Valor) ?? 0;

                var saidasNormal = conta.Lancamentos?
                    .Where(l => l.Tipo == TipoLancamento.Saida && l.Categoria?.ParaTransferencia == false)
                    .Sum(l => l.Valor) ?? 0;

                var transfEnviadas = conta.Lancamentos?
                    .Where(l => l.Tipo == TipoLancamento.Saida && l.Categoria?.ParaTransferencia == true)
                    .Sum(l => l.Valor) ?? 0;

                var transfRecebidas = conta.Lancamentos?
                    .Where(l => l.Tipo == TipoLancamento.Entrada && l.Categoria?.ParaTransferencia == true)
                    .Sum(l => l.Valor) ?? 0;

                var saldoConta = conta.SaldoInicial + (entradasNormal + transfRecebidas) - (saidasNormal + transfEnviadas);

                saldoInicialTotal += conta.SaldoInicial;
                saldoTotalAcumulado += saldoConta;

                var lancsConta = conta.Lancamentos?.OrderBy(l => l.Data).ToList();

                diagnostico.DiagnosticoContas.Add(new DiagnosticoContaDto
                {
                    ContaId = conta.Id,
                    NomeConta = conta.Nome,
                    SaldoInicial = conta.SaldoInicial,
                    TotalEntradas = entradasNormal,
                    TotalSaidas = saidasNormal,
                    TotalTransferenciasEnviadas = transfEnviadas,
                    TotalTransferenciasRecebidas = transfRecebidas,
                    SaldoAtualCalculado = saldoConta,
                    TotalLancamentos = conta.Lancamentos?.Count ?? 0,
                    DiasToleranciaExtrato = conta.DiasToleranciaExtrato,
                    DataPrimeiroLancamento = lancsConta?.FirstOrDefault()?.Data,
                    DataUltimoLancamento = lancsConta?.LastOrDefault()?.Data
                });
            }

            // 2. Resumo Geral
            var totalEntradasGeral = todosLancamentos
                .Where(l => l.Tipo == TipoLancamento.Entrada && l.Categoria?.ParaTransferencia == false)
                .Sum(l => l.Valor);

            var totalSaidasGeral = todosLancamentos
                .Where(l => l.Tipo == TipoLancamento.Saida && l.Categoria?.ParaTransferencia == false)
                .Sum(l => l.Valor);

            var totalTransfSaida = todosLancamentos
                .Where(l => l.Tipo == TipoLancamento.Saida && l.Categoria?.ParaTransferencia == true)
                .Sum(l => l.Valor);

            var totalTransfEntrada = todosLancamentos
                .Where(l => l.Tipo == TipoLancamento.Entrada && l.Categoria?.ParaTransferencia == true)
                .Sum(l => l.Valor);

            diagnostico.ResumoGeral = new ResumoDiagnosticoGeralDto
            {
                SaldoInicialTotalContas = saldoInicialTotal,
                SaldoAtualTotalSistema = saldoTotalAcumulado,
                TotalEntradasSemTransferencia = totalEntradasGeral,
                TotalSaidasSemTransferencia = totalSaidasGeral,
                ResultadoRealAcumulado = totalEntradasGeral - totalSaidasGeral,
                TotalTransferenciasSaida = totalTransfSaida,
                TotalTransferenciasEntrada = totalTransfEntrada,
                DesbalancoTransferencias = totalTransfEntrada - totalTransfSaida
            };

            // 3. Detecção de Duplicados Suspeitos na Base
            var gruposDuplicados = todosLancamentos
                .GroupBy(l => new { l.Data.Date, l.Valor, l.Tipo, l.ContaId })
                .Where(g => g.Count() > 1)
                .ToList();

            foreach (var g in gruposDuplicados)
            {
                var contaNome = g.First().Conta?.Nome ?? "N/A";
                var qtd = g.Count();
                var valorUnitario = g.Key.Valor;
                // Excesso = (Qtd - 1) * Valor (o quanto duplicados inflacionaram)
                var impacto = (qtd - 1) * valorUnitario;

                diagnostico.DuplicadosSuspeitos.Add(new DiagnosticoDuplicadoDto
                {
                    Data = g.Key.Date,
                    Valor = valorUnitario,
                    Tipo = g.Key.Tipo == TipoLancamento.Entrada ? "Entrada" : "Saída",
                    ContaNome = contaNome,
                    QuantidadeDuplicados = qtd,
                    ImpactoFinanceiro = impacto,
                    LancamentosIds = g.Select(x => x.Id).ToList(),
                    Descricoes = g.Select(x => x.Descricao).Distinct().ToList()
                });
            }

            diagnostico.ResumoGeral.TotalDuplicadosIdentificados = diagnostico.DuplicadosSuspeitos.Sum(x => x.QuantidadeDuplicados - 1);
            diagnostico.ResumoGeral.ValorTotalDuplicados = diagnostico.DuplicadosSuspeitos.Sum(x => x.ImpactoFinanceiro);

            // 4. Detecção de Transferências Atípicas / Não pareadas (usando Prazo para Registro no Extrato de cada conta)
            var lancamentosTransferencia = todosLancamentos
                .Where(l => l.Categoria?.ParaTransferencia == true)
                .ToList();

            var contasPorId = contas.ToDictionary(c => c.Id);
            var conciliacao = ConciliadorTransferenciasHelper.Conciliar(lancamentosTransferencia, contasPorId);

            foreach (var t in conciliacao.NaoConciliados)
            {
                contasPorId.TryGetValue(t.ContaId, out var contaT);
                diagnostico.TransferenciasAtipicas.Add(new DiagnosticoTransferenciaAtipicaDto
                {
                    Id = t.Id,
                    Data = t.Data,
                    Descricao = t.Descricao,
                    Valor = t.Valor,
                    Tipo = t.Tipo == TipoLancamento.Entrada ? "Entrada" : "Saída",
                    ContaNome = t.Conta?.Nome ?? "N/A",
                    CategoriaNome = t.Categoria?.Nome ?? "N/A",
                    MotivoAlert = $"Sem contrapartida de mesmo valor em outra conta dentro do prazo de extrato configurado (máx. {contaT?.DiasToleranciaExtrato ?? 0}d nesta conta)."
                });
            }

            diagnostico.TransferenciasConciliadasTolerancia = conciliacao.ParesConciliados
                .Where(p => p.DiferencaDias > 0)
                .OrderByDescending(p => p.Saida.Data)
                .ThenBy(p => p.Saida.Id)
                .Select(p => new DiagnosticoTransferenciaToleranciaDto
                {
                    SaidaId = p.Saida.Id,
                    DataSaida = p.Saida.Data,
                    ContaSaidaNome = p.ContaSaidaNome,
                    DescricaoSaida = p.Saida.Descricao,
                    EntradaId = p.Entrada.Id,
                    DataEntrada = p.Entrada.Data,
                    ContaEntradaNome = p.ContaEntradaNome,
                    DescricaoEntrada = p.Entrada.Descricao,
                    Valor = p.Saida.Valor,
                    DiferencaDias = p.DiferencaDias,
                    ToleranciaPermitidaDias = p.ToleranciaPermitidaDias,
                    ContaRegraNome = p.ContaRegraNome,
                    CruzouViradaMes = p.CruzouViradaMes
                })
                .ToList();

            diagnostico.ResumoGeral.DesbalancoEfetivoTransferencias = conciliacao.NaoConciliados
                .Sum(l => l.Tipo == TipoLancamento.Entrada ? l.Valor : -l.Valor);
            diagnostico.ResumoGeral.TotalParesConciliadosPorTolerancia = diagnostico.TransferenciasConciliadasTolerancia.Count;

            // 5. Suspeitas de Erro de Sinal / Descrição divergente
            foreach (var l in todosLancamentos)
            {
                if (l.EhReembolsoTerceiros) continue;
                if (l.Categoria?.TipoFluxo == TipoFluxoCategoria.EmprestimoOuAmortizacao) continue;
                if (l.Tipo == TipoLancamento.Entrada && l.Categoria?.TipoFluxo == TipoFluxoCategoria.DespesaOperacional) continue;

                var descUpper = (l.Descricao + " " + (l.DescricaoNoExtrato ?? "")).ToUpperInvariant();

                if (l.Tipo == TipoLancamento.Saida && (descUpper.Contains("RENDIMENTO") || descUpper.Contains("RESGATE") || descUpper.Contains("ESTORNO") || descUpper.Contains("PIX RECEBIDO")))
                {
                    diagnostico.ErrosSinalOuTipo.Add(new PossivelErroSinalDto
                    {
                        Id = l.Id,
                        Data = l.Data,
                        Descricao = l.Descricao,
                        Valor = l.Valor,
                        Tipo = "Saída",
                        CategoriaNome = l.Categoria?.Nome ?? "N/A",
                        Suspeita = "Registrado como SAÍDA mas possui termos de RECEITA/ESTORNO na descrição."
                    });
                }
                else if (l.Tipo == TipoLancamento.Entrada && (descUpper.Contains("PAGAMENTO") || descUpper.Contains("TARIFA") || descUpper.Contains("COMPRA") || descUpper.Contains("PIX ENVIADO") || descUpper.Contains("SAQUE")))
                {
                    diagnostico.ErrosSinalOuTipo.Add(new PossivelErroSinalDto
                    {
                        Id = l.Id,
                        Data = l.Data,
                        Descricao = l.Descricao,
                        Valor = l.Valor,
                        Tipo = "Entrada",
                        CategoriaNome = l.Categoria?.Nome ?? "N/A",
                        Suspeita = "Registrado como ENTRADA mas possui termos de DESPESA/PAGAMENTO na descrição."
                    });
                }
            }

            // 6. Evolução Mensal Histórica Completa
            if (todosLancamentos.Any())
            {
                var minData = todosLancamentos.Min(x => x.Data);
                var maxData = todosLancamentos.Max(x => x.Data);

                var cursor = new DateTime(minData.Year, minData.Month, 1);
                var fim = new DateTime(maxData.Year, maxData.Month, 1);

                decimal acumuladoHistorico = saldoInicialTotal;
                decimal acumuladoPuroResultados = saldoInicialTotal;

                while (cursor <= fim)
                {
                    var primeiroDia = cursor;
                    var ultimoDia = cursor.AddMonths(1).AddDays(-1);

                    var lancsMes = todosLancamentos
                        .Where(x => x.Data >= primeiroDia && x.Data <= ultimoDia)
                        .ToList();

                    var entOp = lancsMes.Where(x => x.Tipo == TipoLancamento.Entrada && x.Categoria?.ParaTransferencia == false).Sum(x => x.Valor);
                    var saiOp = lancsMes.Where(x => x.Tipo == TipoLancamento.Saida && x.Categoria?.ParaTransferencia == false).Sum(x => x.Valor);
                    var resOp = entOp - saiOp;

                    var entTransf = lancsMes.Where(x => x.Tipo == TipoLancamento.Entrada && x.Categoria?.ParaTransferencia == true).Sum(x => x.Valor);
                    var saiTransf = lancsMes.Where(x => x.Tipo == TipoLancamento.Saida && x.Categoria?.ParaTransferencia == true).Sum(x => x.Valor);

                    // Somando saldo acumulado de todas as movimentações
                    var entTotal = lancsMes.Where(x => x.Tipo == TipoLancamento.Entrada).Sum(x => x.Valor);
                    var saiTotal = lancsMes.Where(x => x.Tipo == TipoLancamento.Saida).Sum(x => x.Valor);

                    acumuladoHistorico += (entTotal - saiTotal);
                    acumuladoPuroResultados += resOp;

                    var detalhesLancs = lancsMes.Select(l =>
                    {
                        string? notaTol = null;
                        if (conciliacao.ParPorLancamentoId.TryGetValue(l.Id, out var par) && par.DiferencaDias > 0)
                        {
                            notaTol = $"Conciliada (+{par.DiferencaDias}d ≤ {par.ToleranciaPermitidaDias}d {par.ContaRegraNome})";
                        }
                        return new LancamentoDetalheMesDto
                        {
                            Id = l.Id,
                            Data = l.Data,
                            Descricao = l.Descricao,
                            Valor = l.Valor,
                            Tipo = l.Tipo == TipoLancamento.Entrada ? "Entrada" : "Saída",
                            ContaNome = l.Conta?.Nome ?? "N/A",
                            CategoriaNome = l.Categoria?.Nome ?? "N/A",
                            IsTransferencia = l.Categoria?.ParaTransferencia ?? false,
                            NotaConciliacaoTolerancia = notaTol
                        };
                    }).ToList();

                    diagnostico.EvolucaoMensal.Add(new EvolucaoMensalDiagnosticoDto
                    {
                        Ano = cursor.Year,
                        Mes = cursor.Month,
                        MesAnoLabel = cursor.ToString("MMM/yyyy"),
                        EntradasOperacionais = entOp,
                        SaidasOperacionais = saiOp,
                        ResultadoOperacionalMes = resOp,
                        SaldoAcumuladoResultadoMes = acumuladoPuroResultados,
                        EntradasTransferencia = entTransf,
                        SaidasTransferencia = saiTransf,
                        TransferenciasMes = entTransf + saiTransf,
                        SaldoAcumuladoFimMes = acumuladoHistorico,
                        DivergenciaSaldo = acumuladoHistorico - acumuladoPuroResultados,
                        LancamentosMes = detalhesLancs
                    });

                    cursor = cursor.AddMonths(1);
                }
            }

            return diagnostico;
        }
    }
}
