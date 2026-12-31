using GestorContas.Web.Models;
using GestorContas.Web.Models.Enums;

namespace GestorContas.Web.Services.Conciliacao
{
    public class ParTransferenciaConciliado
    {
        public Lancamento Saida { get; set; } = null!;
        public Lancamento Entrada { get; set; } = null!;
        public string ContaSaidaNome { get; set; } = string.Empty;
        public string ContaEntradaNome { get; set; } = string.Empty;
        public int DiferencaDias { get; set; }
        public int ToleranciaPermitidaDias { get; set; }
        public string ContaRegraNome { get; set; } = string.Empty;
        public bool CruzouViradaMes =>
            Saida.Data.Year != Entrada.Data.Year || Saida.Data.Month != Entrada.Data.Month;
    }

    public class ResultadoConciliacaoTransferencias
    {
        public List<ParTransferenciaConciliado> ParesConciliados { get; set; } = new();
        public HashSet<int> IdsConciliados { get; set; } = new();
        public Dictionary<int, ParTransferenciaConciliado> ParPorLancamentoId { get; set; } = new();
        public List<Lancamento> NaoConciliados { get; set; } = new();
    }

    public static class ConciliadorTransferenciasHelper
    {
        /// <summary>
        /// Concilia pares 1-para-1 de transferências entre contas usando primeiro correspondência
        /// exata na mesma data (0 dias) e, em seguida, a tolerância configurada por conta
        /// (DiasToleranciaExtrato), priorizando a menor defasagem de dias.
        /// </summary>
        public static ResultadoConciliacaoTransferencias Conciliar(
            IReadOnlyList<Lancamento> transferencias,
            IReadOnlyDictionary<int, Conta> contasPorId)
        {
            var resultado = new ResultadoConciliacaoTransferencias();

            var saidas = transferencias
                .Where(l => l.Tipo == TipoLancamento.Saida)
                .OrderBy(l => l.Data.Date)
                .ThenBy(l => l.Id)
                .ToList();

            var entradas = transferencias
                .Where(l => l.Tipo == TipoLancamento.Entrada)
                .OrderBy(l => l.Data.Date)
                .ThenBy(l => l.Id)
                .ToList();

            var usadasSaida = new HashSet<int>();
            var usadasEntrada = new HashSet<int>();

            // Passo 1: pareamento exato no mesmo dia (0 dias)
            foreach (var s in saidas)
            {
                var e = entradas.FirstOrDefault(x =>
                    !usadasEntrada.Contains(x.Id) &&
                    x.ContaId != s.ContaId &&
                    x.Valor == s.Valor &&
                    x.Data.Date == s.Data.Date);

                if (e != null)
                {
                    RegistrarPar(resultado, usadasSaida, usadasEntrada, s, e, 0, 0, contasPorId, string.Empty);
                }
            }

            // Passo 2: pareamento dentro do prazo configurado por conta (1 <= diff <= tolMax)
            var candidatos = new List<(Lancamento Saida, Lancamento Entrada, int Diff, int TolMax, string ContaRegra)>();
            foreach (var s in saidas)
            {
                if (usadasSaida.Contains(s.Id)) continue;

                contasPorId.TryGetValue(s.ContaId, out var contaSaida);
                var tolSaida = Math.Max(0, contaSaida?.DiasToleranciaExtrato ?? 0);

                foreach (var e in entradas)
                {
                    if (usadasEntrada.Contains(e.Id)) continue;
                    if (e.ContaId == s.ContaId || e.Valor != s.Valor) continue;

                    contasPorId.TryGetValue(e.ContaId, out var contaEntrada);
                    var tolEntrada = Math.Max(0, contaEntrada?.DiasToleranciaExtrato ?? 0);
                    var tolMax = Math.Max(tolSaida, tolEntrada);
                    if (tolMax <= 0) continue;

                    var diff = (int)Math.Abs((e.Data.Date - s.Data.Date).TotalDays);
                    if (diff >= 1 && diff <= tolMax)
                    {
                        var contaRegra = tolSaida >= tolEntrada
                            ? (contaSaida?.Nome ?? "Conta Origem")
                            : (contaEntrada?.Nome ?? "Conta Destino");
                        candidatos.Add((s, e, diff, tolMax, contaRegra));
                    }
                }
            }

            foreach (var c in candidatos
                .OrderBy(x => x.Diff)
                .ThenBy(x => x.Saida.Data.Date)
                .ThenBy(x => x.Saida.Id)
                .ThenBy(x => x.Entrada.Id))
            {
                if (usadasSaida.Contains(c.Saida.Id) || usadasEntrada.Contains(c.Entrada.Id))
                    continue;

                RegistrarPar(resultado, usadasSaida, usadasEntrada, c.Saida, c.Entrada, c.Diff, c.TolMax, contasPorId, c.ContaRegra);
            }

            resultado.NaoConciliados = transferencias
                .Where(l => !resultado.IdsConciliados.Contains(l.Id))
                .OrderBy(l => l.Data)
                .ThenBy(l => l.Id)
                .ToList();

            return resultado;
        }

        private static void RegistrarPar(
            ResultadoConciliacaoTransferencias resultado,
            HashSet<int> usadasSaida,
            HashSet<int> usadasEntrada,
            Lancamento saida,
            Lancamento entrada,
            int diff,
            int tolMax,
            IReadOnlyDictionary<int, Conta> contasPorId,
            string contaRegra)
        {
            usadasSaida.Add(saida.Id);
            usadasEntrada.Add(entrada.Id);
            resultado.IdsConciliados.Add(saida.Id);
            resultado.IdsConciliados.Add(entrada.Id);

            contasPorId.TryGetValue(saida.ContaId, out var cs);
            contasPorId.TryGetValue(entrada.ContaId, out var ce);

            var par = new ParTransferenciaConciliado
            {
                Saida = saida,
                Entrada = entrada,
                ContaSaidaNome = cs?.Nome ?? saida.Conta?.Nome ?? "N/A",
                ContaEntradaNome = ce?.Nome ?? entrada.Conta?.Nome ?? "N/A",
                DiferencaDias = diff,
                ToleranciaPermitidaDias = tolMax,
                ContaRegraNome = contaRegra
            };

            resultado.ParesConciliados.Add(par);
            resultado.ParPorLancamentoId[saida.Id] = par;
            resultado.ParPorLancamentoId[entrada.Id] = par;
        }
    }
}
