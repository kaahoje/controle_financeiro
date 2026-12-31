using GestorContas.Web.Models;
using GestorContas.Web.Services.Conciliacao.Dtos;
using System;
using System.Collections.Generic;
using System.Linq;

namespace GestorContas.Web.Services.Conciliacao
{
    /// <summary>
    /// Estratégia de correspondência 1-para-1 em 2 passagens:
    /// 1) Assinatura única OFX (ChaveOfx); 2) Fallback por Data, Valor e Tipo (protegendo registros já autenticados por outro OFX).
    /// </summary>
    public class MatchExatoConciliacaoStrategy : IConciliacaoExtratoStrategy
    {
        public ResultadoConciliacaoDto Conciliar(List<ItemExtratoDto> itensExtrato, List<Lancamento> lancamentosDb)
        {
            var resultado = new ResultadoConciliacaoDto();
            var matchedDbIds = new HashSet<int>();
            var pareadosPorIndice = new Dictionary<int, (Lancamento Match, bool PodeVincularOfx)>();

            // Passagem 1: Match exato pela assinatura única OFX
            for (int i = 0; i < itensExtrato.Count; i++)
            {
                var item = itensExtrato[i];
                if (string.IsNullOrWhiteSpace(item.ChaveOfx)) continue;

                var matchOfx = lancamentosDb.FirstOrDefault(e =>
                    !matchedDbIds.Contains(e.Id) &&
                    !string.IsNullOrWhiteSpace(e.ChaveOfx) &&
                    string.Equals(e.ChaveOfx, item.ChaveOfx, StringComparison.OrdinalIgnoreCase));

                if (matchOfx != null)
                {
                    matchedDbIds.Add(matchOfx.Id);
                    pareadosPorIndice[i] = (matchOfx, false);
                }
            }

            // Passagem 2: Fallback por Data, Valor e Tipo
            for (int i = 0; i < itensExtrato.Count; i++)
            {
                if (pareadosPorIndice.ContainsKey(i)) continue;
                var item = itensExtrato[i];
                bool itemTemOfx = !string.IsNullOrWhiteSpace(item.ChaveOfx);

                var candidatos = lancamentosDb.Where(e =>
                    !matchedDbIds.Contains(e.Id) &&
                    e.Data.Date == item.Data.Date &&
                    e.Valor == item.Valor &&
                    e.Tipo == item.Tipo &&
                    (!itemTemOfx || !VerificadorDuplicidadeHelper.PossuiAutenticacaoOfx(e)))
                    .ToList();

                var match = EscolherMelhorCandidato(item.Descricao, candidatos);
                if (match != null)
                {
                    matchedDbIds.Add(match.Id);
                    pareadosPorIndice[i] = (match, itemTemOfx && !VerificadorDuplicidadeHelper.PossuiAutenticacaoOfx(match));
                }
            }

            for (int i = 0; i < itensExtrato.Count; i++)
            {
                var item = itensExtrato[i];
                if (pareadosPorIndice.TryGetValue(i, out var par))
                {
                    resultado.Conciliados.Add(new ItemConciliadoDto
                    {
                        Extrato = item,
                        PodeVincularOfx = par.PodeVincularOfx,
                        Sistema = new ItemSistemaDto
                        {
                            Id = par.Match.Id,
                            Data = par.Match.Data,
                            Descricao = par.Match.Descricao,
                            Valor = par.Match.Valor,
                            Tipo = par.Match.Tipo,
                            CategoriaNome = par.Match.Categoria?.Nome ?? "Sem Categoria",
                            FitIdOfx = par.Match.FitIdOfx
                        }
                    });
                }
                else
                {
                    resultado.ApenasExtrato.Add(item);
                }
            }

            resultado.ApenasSistema = lancamentosDb
                .Where(e => !matchedDbIds.Contains(e.Id))
                .Select(e => new ItemSistemaDto
                {
                    Id = e.Id,
                    Data = e.Data,
                    Descricao = e.Descricao,
                    Valor = e.Valor,
                    Tipo = e.Tipo,
                    CategoriaNome = e.Categoria?.Nome ?? "Sem Categoria",
                    FitIdOfx = e.FitIdOfx
                })
                .ToList();

            return resultado;
        }

        public List<ResultadoVerificacaoDuplicadoDto> VerificarDuplicados(List<ItemExtratoDto> itensExtrato, List<Lancamento> lancamentosDb, List<Lancamento>? historicoCompletoDb = null)
        {
            var matchedIds = new HashSet<int>();
            var pareadosPorIndice = new Dictionary<int, (Lancamento Match, bool PodeVincularOfx)>();
            var baseHistorico = historicoCompletoDb ?? lancamentosDb;

            // Passagem 1: Match exato pela assinatura única OFX
            for (int i = 0; i < itensExtrato.Count; i++)
            {
                var item = itensExtrato[i];
                if (string.IsNullOrWhiteSpace(item.ChaveOfx)) continue;

                var matchOfx = lancamentosDb.FirstOrDefault(e =>
                    !matchedIds.Contains(e.Id) &&
                    !string.IsNullOrWhiteSpace(e.ChaveOfx) &&
                    string.Equals(e.ChaveOfx, item.ChaveOfx, StringComparison.OrdinalIgnoreCase));

                if (matchOfx != null)
                {
                    matchedIds.Add(matchOfx.Id);
                    pareadosPorIndice[i] = (matchOfx, false);
                }
            }

            // Passagem 2: Fallback por Data, Valor e Tipo (não pareia registro OFX distinto com outro registro já autenticado por OFX)
            for (int i = 0; i < itensExtrato.Count; i++)
            {
                if (pareadosPorIndice.ContainsKey(i)) continue;
                var item = itensExtrato[i];
                bool itemTemOfx = !string.IsNullOrWhiteSpace(item.ChaveOfx);

                var candidatos = lancamentosDb.Where(e =>
                    !matchedIds.Contains(e.Id) &&
                    e.Data.Date == item.Data.Date &&
                    e.Valor == item.Valor &&
                    e.Tipo == item.Tipo &&
                    (!itemTemOfx || !VerificadorDuplicidadeHelper.PossuiAutenticacaoOfx(e)))
                    .ToList();

                var match = EscolherMelhorCandidato(item.Descricao, candidatos);
                if (match != null)
                {
                    matchedIds.Add(match.Id);
                    pareadosPorIndice[i] = (match, itemTemOfx && !VerificadorDuplicidadeHelper.PossuiAutenticacaoOfx(match));
                }
            }

            var resultados = new List<ResultadoVerificacaoDuplicadoDto>(itensExtrato.Count);
            for (int i = 0; i < itensExtrato.Count; i++)
            {
                var item = itensExtrato[i];
                if (pareadosPorIndice.TryGetValue(i, out var par))
                {
                    resultados.Add(new ResultadoVerificacaoDuplicadoDto
                    {
                        Status = "duplicado",
                        DbId = par.Match.Id,
                        DescricaoDb = par.Match.Descricao,
                        CategoriaIdSugerida = par.Match.CategoriaId,
                        CategoriaNomeSugerida = par.Match.Categoria?.Nome,
                        PodeVincularOfx = par.PodeVincularOfx
                    });
                }
                else
                {
                    Lancamento? melhorMatch = EncontrarMelhorMatchDescricao(item.Descricao, baseHistorico);

                    if (melhorMatch != null)
                    {
                        item.Tipo = melhorMatch.Tipo;

                        resultados.Add(new ResultadoVerificacaoDuplicadoDto
                        {
                            Status = "novo",
                            CategoriaIdSugerida = melhorMatch.CategoriaId,
                            CategoriaNomeSugerida = melhorMatch.Categoria?.Nome,
                            TipoSugerido = melhorMatch.Tipo
                        });
                    }
                    else
                    {
                        resultados.Add(new ResultadoVerificacaoDuplicadoDto
                        {
                            Status = "novo"
                        });
                    }
                }
            }

            return resultados;
        }

        private Lancamento? EscolherMelhorCandidato(string descricaoExtrato, List<Lancamento> candidatos)
        {
            if (!candidatos.Any()) return null;
            if (candidatos.Count == 1 || string.IsNullOrWhiteSpace(descricaoExtrato))
                return candidatos[0];

            var descNorm = NormalizarTexto(descricaoExtrato);
            return candidatos.FirstOrDefault(c =>
                       NormalizarTexto(c.Descricao) == descNorm ||
                       (!string.IsNullOrEmpty(c.DescricaoNoExtrato) && NormalizarTexto(c.DescricaoNoExtrato) == descNorm))
                   ?? candidatos.FirstOrDefault(c =>
                       NormalizarTexto(c.Descricao).Contains(descNorm) ||
                       descNorm.Contains(NormalizarTexto(c.Descricao)) ||
                       (!string.IsNullOrEmpty(c.DescricaoNoExtrato) &&
                        (NormalizarTexto(c.DescricaoNoExtrato).Contains(descNorm) || descNorm.Contains(NormalizarTexto(c.DescricaoNoExtrato)))))
                   ?? candidatos[0];
        }

        private Lancamento? EncontrarMelhorMatchDescricao(string descricaoExtrato, List<Lancamento> lancamentos)
        {
            if (string.IsNullOrWhiteSpace(descricaoExtrato) || lancamentos == null || !lancamentos.Any())
                return null;

            var descNorm = NormalizarTexto(descricaoExtrato);
            if (string.IsNullOrEmpty(descNorm))
                return null;

            // 1ª Preferência: Descricao exata (ignorando caixa e acentos)
            var match1 = lancamentos.FirstOrDefault(l => NormalizarTexto(l.Descricao) == descNorm);
            if (match1 != null) return match1;

            // 2ª Preferência: DescricaoNoExtrato exata
            var match2 = lancamentos.FirstOrDefault(l => !string.IsNullOrEmpty(l.DescricaoNoExtrato) && NormalizarTexto(l.DescricaoNoExtrato) == descNorm);
            if (match2 != null) return match2;

            // 3ª Preferência: Descricao contida ou que contém (aproximação por sub-string)
            var match3 = lancamentos.FirstOrDefault(l => NormalizarTexto(l.Descricao).Contains(descNorm) || descNorm.Contains(NormalizarTexto(l.Descricao)));
            if (match3 != null) return match3;

            // 4ª Preferência: DescricaoNoExtrato contida ou que contém
            var match4 = lancamentos.FirstOrDefault(l => !string.IsNullOrEmpty(l.DescricaoNoExtrato) && (NormalizarTexto(l.DescricaoNoExtrato).Contains(descNorm) || descNorm.Contains(NormalizarTexto(l.DescricaoNoExtrato))));
            if (match4 != null) return match4;

            return null;
        }

        private string NormalizarTexto(string texto)
        {
            if (string.IsNullOrWhiteSpace(texto)) return string.Empty;
            return texto.Trim().ToLowerInvariant();
        }
    }
}
