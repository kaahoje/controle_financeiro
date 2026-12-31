using GestorContas.Web.Models;
using GestorContas.Web.Models.Enums;
using GestorContas.Web.Services.Diagnostico.Dtos;
using System;
using System.Collections.Generic;
using System.Linq;

namespace GestorContas.Web.Services.Conciliacao
{
    public static class VerificadorDuplicidadeHelper
    {
        public static bool PossuiAutenticacaoOfx(Lancamento l) =>
            !string.IsNullOrWhiteSpace(l.ChaveOfx) || !string.IsNullOrWhiteSpace(l.FitIdOfx);

        public static string ObterAssinaturaOfx(Lancamento l) =>
            (!string.IsNullOrWhiteSpace(l.ChaveOfx) ? l.ChaveOfx : l.FitIdOfx)!.Trim();

        public static (HashSet<int> IdsSuspeitos, List<DiagnosticoDuplicadoDto> GruposSuspeitos) AnalisarDuplicidadesNaBase(IEnumerable<Lancamento> lancamentos)
        {
            var idsSuspeitos = new HashSet<int>();
            var gruposSuspeitos = new List<DiagnosticoDuplicadoDto>();

            var grupos = lancamentos
                .GroupBy(l => new { l.ContaId, Data = l.Data.Date, l.Valor, l.Tipo })
                .Where(g => g.Count() > 1);

            foreach (var g in grupos)
            {
                var lista = g.OrderBy(x => x.Id).ToList();
                var comOfx = lista.Where(PossuiAutenticacaoOfx).ToList();
                var semOfx = lista.Where(x => !PossuiAutenticacaoOfx(x)).ToList();

                // Caso 1: nenhum lançamento possui OFX -> regra clássica (todos no grupo são suspeitos)
                if (comOfx.Count == 0)
                {
                    foreach (var item in semOfx)
                        idsSuspeitos.Add(item.Id);

                    gruposSuspeitos.Add(CriarDto(g.Key.Data, g.Key.Valor, g.Key.Tipo, lista, semOfx.Count, (semOfx.Count - 1) * g.Key.Valor));
                    continue;
                }

                // Caso 2 e 3: há lançamentos autenticados por OFX
                var repetidosOfx = comOfx
                    .GroupBy(ObterAssinaturaOfx, StringComparer.OrdinalIgnoreCase)
                    .Where(sg => sg.Count() > 1)
                    .ToList();

                int excessoOfx = 0;
                foreach (var sg in repetidosOfx)
                {
                    excessoOfx += sg.Count() - 1;
                    foreach (var item in sg)
                        idsSuspeitos.Add(item.Id);
                }

                foreach (var item in semOfx)
                    idsSuspeitos.Add(item.Id);

                int excessoTotal = semOfx.Count + excessoOfx;
                if (excessoTotal > 0)
                {
                    var envolvidos = lista.Where(x => idsSuspeitos.Contains(x.Id)).ToList();
                    gruposSuspeitos.Add(CriarDto(
                        g.Key.Data,
                        g.Key.Valor,
                        g.Key.Tipo,
                        envolvidos.Any() ? envolvidos : lista,
                        excessoTotal + 1,
                        excessoTotal * g.Key.Valor));
                }
            }

            return (idsSuspeitos, gruposSuspeitos);
        }

        public static HashSet<int> ObterIdsDuplicadosSuspeitos(IEnumerable<Lancamento> lancamentos) =>
            AnalisarDuplicidadesNaBase(lancamentos).IdsSuspeitos;

        private static DiagnosticoDuplicadoDto CriarDto(
            DateTime data,
            decimal valor,
            TipoLancamento tipo,
            List<Lancamento> itens,
            int quantidadeDuplicados,
            decimal impactoFinanceiro)
        {
            return new DiagnosticoDuplicadoDto
            {
                Data = data,
                Valor = valor,
                Tipo = tipo == TipoLancamento.Entrada ? "Entrada" : "Saída",
                ContaNome = itens.First().Conta?.Nome ?? "N/A",
                QuantidadeDuplicados = quantidadeDuplicados,
                ImpactoFinanceiro = impactoFinanceiro,
                LancamentosIds = itens.Select(x => x.Id).ToList(),
                Descricoes = itens.Select(x => x.Descricao).Distinct().ToList()
            };
        }
    }
}
