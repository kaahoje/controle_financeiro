using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.EntityFrameworkCore;
using GestorContas.Web.Data;
using GestorContas.Web.Models;
using GestorContas.Web.Models.Enums;
using System;
using System.Linq;
using System.Threading.Tasks;
using GestorContas.Web.Models.ViewModels;
using GestorContas.Web.Services.Conciliacao;
using GestorContas.Web.Services.Conciliacao.Dtos;
using System.Collections.Generic;

namespace GestorContas.Web.Controllers
{
    public class LancamentosController : Controller
    {
        private readonly AppDbContext _context;
        private readonly IConciliacaoBancariaService _conciliacaoService;

        public LancamentosController(AppDbContext context, IConciliacaoBancariaService conciliacaoService)
        {
            _context = context;
            _conciliacaoService = conciliacaoService;
        }

        private bool IsAjaxRequest => Request.Headers["X-Requested-With"] == "XMLHttpRequest";

        // GET: Lancamentos
        public async Task<IActionResult> Index(int? mes, int? ano, int? categoriaId, int? contaId, TipoLancamento? tipo, bool? paraTransferencia, bool agruparPorData = false, bool todos = false)
        {
            var dataAtual = DateTime.Today;
            var mesAtual = mes ?? dataAtual.Month;
            var anoAtual = ano ?? dataAtual.Year;

            ViewBag.AgruparPorData = agruparPorData;

            ViewBag.MesSelecionado = mes ?? dataAtual.Month;
            ViewBag.AnoSelecionado = anoAtual;
            ViewBag.Meses = Enumerable.Range(1, 12)
                .Select(m => new { Id = m, Nome = new DateTime(2000, m, 1).ToString("MMMM") })
                .ToList();
            ViewBag.Anos = Enumerable.Range(DateTime.Today.Year - 5, 10).ToList();
            ViewBag.Tipos = Enum.GetValues(typeof(TipoLancamento)).Cast<TipoLancamento>();
            ViewBag.Categorias = new SelectList(await _context.Categorias.OrderBy(c => c.Nome).ToListAsync(), "Id", "Nome", categoriaId);
            ViewBag.Contas = new SelectList(await _context.Contas.OrderBy(c => c.Nome).ToListAsync(), "Id", "Nome", contaId);

            var query = _context.Lancamentos
                .Include(l => l.Categoria)
                .Include(l => l.Conta)
                .AsQueryable();

            if (mes != 0 && ano != 0)
            {
                query = query.Where(l => l.Data.Year == anoAtual && l.Data.Month == mesAtual);
            }
            else if (mes != 0)
            {
                query = query.Where(l => l.Data.Month == mesAtual);
            }
            else if (ano != 0)
            {
                query = query.Where(l => l.Data.Year == anoAtual);
            }
            
            ViewBag.MesSelecionado = mes ?? (todos ? 0 : dataAtual.Month);
            ViewBag.AnoSelecionado = ano ?? (todos ? 0 : dataAtual.Year);

            if (categoriaId.HasValue)
            {
                query = query.Where(l => l.CategoriaId == categoriaId.Value);
            }

            if (contaId.HasValue)
            {
                query = query.Where(l => l.ContaId == contaId.Value);
            }

            if (tipo.HasValue)
            {
                query = query.Where(l => l.Tipo == tipo.Value);
            }
            if (paraTransferencia.HasValue)
            {
                query = query.Where(l => l.Categoria.ParaTransferencia == paraTransferencia.Value);
            }

            var lancamentos = await query
                .OrderByDescending(l => l.Data)
                .ThenByDescending(l => l.Id)
                .ToListAsync();

            // Calcular totais - Ignorando transferências internas para refletir receitas/despesas reais
            ViewBag.TotalEntradas = lancamentos.Where(x => x.Categoria?.ParaTransferencia == false).Where(l => l.Tipo == TipoLancamento.Entrada).Sum(l => l.Valor);
            ViewBag.TotalSaidas = lancamentos.Where(x => x.Categoria?.ParaTransferencia == false).Where(l => l.Tipo == TipoLancamento.Saida).Sum(l => l.Valor);
            ViewBag.Saldo = ViewBag.TotalEntradas - ViewBag.TotalSaidas;

            return View(lancamentos);
        }

        private async Task<DateTime> ObterDataUltimoLancamentoFiltrado(int? mes, int? ano, int? categoriaId, int? contaId, TipoLancamento? tipo, bool? paraTransferencia)
        {
            var dataAtual = DateTime.Today;
            var mesAtual = mes ?? dataAtual.Month;
            var anoAtual = ano ?? dataAtual.Year;

            var query = _context.Lancamentos.AsQueryable();

            if (mes != 0 && ano != 0)
            {
                query = query.Where(l => l.Data.Year == anoAtual && l.Data.Month == mesAtual);
            }
            else if (mes != 0)
            {
                query = query.Where(l => l.Data.Month == mesAtual);
            }
            else if (ano != 0)
            {
                query = query.Where(l => l.Data.Year == anoAtual);
            }

            if (categoriaId.HasValue)
            {
                query = query.Where(l => l.CategoriaId == categoriaId.Value);
            }

            if (contaId.HasValue)
            {
                query = query.Where(l => l.ContaId == contaId.Value);
            }

            if (tipo.HasValue)
            {
                query = query.Where(l => l.Tipo == tipo.Value);
            }
            if (paraTransferencia.HasValue)
            {
                query = query.Where(l => l.Categoria.ParaTransferencia == paraTransferencia.Value);
            }

            var ultimo = await query.OrderByDescending(l => l.Id).FirstOrDefaultAsync();
            return ultimo?.Data ?? dataAtual;
        }

        // GET: Lancamentos/Create
        public async Task<IActionResult> Create(int? mes, int? ano, int? categoriaId, int? contaId, TipoLancamento? tipo, bool? paraTransferencia)
        {
            ViewData["CategoriaId"] = new SelectList(await _context.Categorias.OrderBy(c => c.Nome).ToListAsync(), "Id", "Nome");
            ViewData["ContaId"] = new SelectList(await _context.Contas.Where(c => c.Ativa).OrderBy(c => c.Nome).ToListAsync(), "Id", "Nome");
            
            var dataInicial = await ObterDataUltimoLancamentoFiltrado(mes, ano, categoriaId, contaId, tipo, paraTransferencia);
            var model = new Lancamento { Data = dataInicial };

            if (IsAjaxRequest)
                return PartialView(model);
                
            return View(model);
        }

        // POST: Lancamentos/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("Id,Descricao,Valor,Tipo,Data,CategoriaId,ContaId,EhRetiradaLucro,EhReembolsoTerceiros")] Lancamento lancamento)
        {
            if (ModelState.IsValid)
            {
                _context.Add(lancamento);
                await _context.SaveChangesAsync();
                TempData["MensagemSucesso"] = "Lançamento cadastrado com sucesso!";
                
                if (IsAjaxRequest)
                    return Json(new { success = true });
                    
                return RedirectToAction(nameof(Index));
            }
            ViewData["CategoriaId"] = new SelectList(await _context.Categorias.OrderBy(c => c.Nome).ToListAsync(), "Id", "Nome", lancamento.CategoriaId);
            ViewData["ContaId"] = new SelectList(await _context.Contas.Where(c => c.Ativa).OrderBy(c => c.Nome).ToListAsync(), "Id", "Nome", lancamento.ContaId);
            
            if (IsAjaxRequest)
                return PartialView(lancamento);
                
            return View(lancamento);
        }

        // GET: Lancamentos/Edit/5
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var lancamento = await _context.Lancamentos.FindAsync(id);
            if (lancamento == null)
            {
                return NotFound();
            }
            ViewData["CategoriaId"] = new SelectList(await _context.Categorias.OrderBy(c => c.Nome).ToListAsync(), "Id", "Nome", lancamento.CategoriaId);
            ViewData["ContaId"] = new SelectList(await _context.Contas.Where(c => c.Ativa).OrderBy(c => c.Nome).ToListAsync(), "Id", "Nome", lancamento.ContaId);
            
            if (IsAjaxRequest)
                return PartialView(lancamento);
                
            return View(lancamento);
        }

        // POST: Lancamentos/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, [Bind("Id,Descricao,Valor,Tipo,Data,CategoriaId,ContaId,EhRetiradaLucro,EhReembolsoTerceiros")] Lancamento lancamento)
        {
            if (id != lancamento.Id)
            {
                return NotFound();
            }

            if (ModelState.IsValid)
            {
                try
                {
                    var existente = await _context.Lancamentos.FindAsync(id);
                    if (existente == null)
                        return NotFound();

                    existente.Descricao = lancamento.Descricao;
                    existente.Valor = lancamento.Valor;
                    existente.Tipo = lancamento.Tipo;
                    existente.Data = lancamento.Data;
                    existente.CategoriaId = lancamento.CategoriaId;
                    existente.ContaId = lancamento.ContaId;
                    existente.EhRetiradaLucro = lancamento.EhRetiradaLucro;
                    existente.EhReembolsoTerceiros = lancamento.EhReembolsoTerceiros;

                    await _context.SaveChangesAsync();
                    TempData["MensagemSucesso"] = "Lançamento atualizado com sucesso!";
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (!LancamentoExists(lancamento.Id))
                    {
                        return NotFound();
                    }
                    else
                    {
                        throw;
                    }
                }
                
                if (IsAjaxRequest)
                    return Json(new { success = true });
                    
                return RedirectToAction(nameof(Index));
            }
            ViewData["CategoriaId"] = new SelectList(await _context.Categorias.OrderBy(c => c.Nome).ToListAsync(), "Id", "Nome", lancamento.CategoriaId);
            ViewData["ContaId"] = new SelectList(await _context.Contas.Where(c => c.Ativa).OrderBy(c => c.Nome).ToListAsync(), "Id", "Nome", lancamento.ContaId);
            
            if (IsAjaxRequest)
                return PartialView(lancamento);
                
            return View(lancamento);
        }

        // GET: Lancamentos/Delete/5
        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null)
            {
                return NotFound();
            }

            var lancamento = await _context.Lancamentos
                .Include(l => l.Categoria)
                .Include(l => l.Conta)
                .FirstOrDefaultAsync(m => m.Id == id);

            if (lancamento == null)
            {
                return NotFound();
            }

            if (IsAjaxRequest)
                return PartialView(lancamento);

            return View(lancamento);
        }

        // POST: Lancamentos/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var lancamento = await _context.Lancamentos.FindAsync(id);
            if (lancamento != null)
            {
                _context.Lancamentos.Remove(lancamento);
                await _context.SaveChangesAsync();
                TempData["MensagemSucesso"] = "Lançamento excluído com sucesso!";
            }
            
            if (IsAjaxRequest)
                return Json(new { success = true });
                
            return RedirectToAction(nameof(Index));
        }

        public async Task<IActionResult> Transferencia(int? mes, int? ano, int? categoriaId, int? contaId, TipoLancamento? tipo, bool? paraTransferencia)
        {
            ViewData["CategoriaId"] = new SelectList(await _context.Categorias.Where(c => c.ParaTransferencia).OrderBy(c => c.Nome).ToListAsync(), "Id", "Nome");
            ViewData["ContaId"] = new SelectList(await _context.Contas.Where(c => c.Ativa).OrderBy(c => c.Nome).ToListAsync(), "Id", "Nome");
            
            var dataInicial = await ObterDataUltimoLancamentoFiltrado(mes, ano, categoriaId, contaId, tipo, paraTransferencia);
            var model = new GestorContas.Web.Models.ViewModels.TransferenciaViewModel { Data = dataInicial };

            if (IsAjaxRequest)
                return PartialView(model);
                
            return View(model);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Transferencia(TransferenciaViewModel model)
        {
            if (model.ContaSaidaId == model.ContaEntradaId)
            {
                ModelState.AddModelError("ContaEntradaId", "A conta de entrada deve ser diferente da conta de saída.");
            }

            if (ModelState.IsValid)
            {
                using var transaction = await _context.Database.BeginTransactionAsync();
                try
                {
                    // 1. Lançamento de Saída
                    var lancamentoSaida = new Lancamento
                    {
                        Descricao = $"{model.Descricao} (Saída)",
                        Valor = model.Valor,
                        Tipo = TipoLancamento.Saida,
                        Data = model.Data,
                        CategoriaId = model.CategoriaId,
                        ContaId = model.ContaSaidaId
                    };

                    // 2. Lançamento de Entrada
                    var lancamentoEntrada = new Lancamento
                    {
                        Descricao = $"{model.Descricao} (Entrada)",
                        Valor = model.Valor,
                        Tipo = TipoLancamento.Entrada,
                        Data = model.Data,
                        CategoriaId = model.CategoriaId,
                        ContaId = model.ContaEntradaId
                    };

                    _context.Lancamentos.AddRange(lancamentoSaida, lancamentoEntrada);
                    await _context.SaveChangesAsync();
                    await transaction.CommitAsync();

                    TempData["MensagemSucesso"] = "Transferência realizada com sucesso!";
                    
                    if (IsAjaxRequest)
                        return Json(new { success = true });
                        
                    return RedirectToAction(nameof(Index));
                }
                catch (Exception)
                {
                    await transaction.RollbackAsync();
                    ModelState.AddModelError("", "Erro ao processar a transferência.");
                }
            }

            ViewData["CategoriaId"] = new SelectList(await _context.Categorias.Where(c => c.ParaTransferencia).OrderBy(c => c.Nome).ToListAsync(), "Id", "Nome", model.CategoriaId);
            ViewData["ContaId"] = new SelectList(await _context.Contas.Where(c => c.Ativa).OrderBy(c => c.Nome).ToListAsync(), "Id", "Nome");
            
            if (IsAjaxRequest)
                return PartialView(model);
                
            return View(model);
        }

        public async Task<IActionResult> GetLancamentosPorCategoria(int mes, int ano, int categoriaId)
        {
            var primeiroDiaMes = new DateTime(ano, mes, 1);
            var ultimoDiaMes = primeiroDiaMes.AddMonths(1).AddDays(-1);

            var lancamentos = await _context.Lancamentos
                .Include(l => l.Conta)
                .Include(l => l.Categoria)
                .Where(l => l.CategoriaId == categoriaId
                            && l.Data >= primeiroDiaMes && l.Data <= ultimoDiaMes
                            && !l.EhReembolsoTerceiros
                            && (l.Conta == null || l.Conta.ConsiderarNoDiagnostico))
                .OrderByDescending(l => l.Data)
                .ToListAsync();

            var viewModel = new LancamentosAgrupadosViewModel
            {
                CategoriaNome = (await _context.Categorias.FindAsync(categoriaId))?.Nome,
                TotalGeral = lancamentos.Sum(l => l.Tipo == TipoLancamento.Saida ? l.Valor : -l.Valor),
                GruposPorConta = lancamentos
                    .GroupBy(l => l.Conta?.Nome ?? "Sem Conta")
                    .Select(g => new GrupoContaViewModel
                    {
                        ContaNome = g.Key,
                        TotalConta = g.Sum(l => l.Tipo == TipoLancamento.Saida ? l.Valor : -l.Valor),
                        Lancamentos = g.ToList()
                    })
                    .OrderBy(x => x.ContaNome)
                    .ToList()
            };

            return PartialView("_LancamentosPorCategoria", viewModel);
        }

        public async Task<IActionResult> ImportarExtrato()
        {
            ViewBag.Categorias = new SelectList(await _context.Categorias.OrderBy(c => c.Nome).ToListAsync(), "Id", "Nome");
            ViewBag.Contas = new SelectList(await _context.Contas.Where(c => c.Ativa).OrderBy(c => c.Nome).ToListAsync(), "Id", "Nome");
            
            if (IsAjaxRequest)
                return PartialView();
                
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SalvarLancamentosImportados([FromBody] List<Lancamento> lancamentos)
        {
            if (lancamentos == null || !lancamentos.Any())
            {
                return BadRequest("Nenhum lançamento para salvar.");
            }

            try
            {
                var salvos = await _conciliacaoService.SalvarLancamentosImportadosAsync(lancamentos);
                return Json(new { success = true, message = $"{salvos} lançamentos salvos com sucesso!" });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = "Erro ao salvar lançamentos: " + ex.Message });
            }
        }

        [HttpGet]
        public async Task<IActionResult> GetDescricoes(string term)
        {
            var query = _context.Lancamentos.AsQueryable();
            
            if (!string.IsNullOrEmpty(term))
            {
                query = query.Where(l => l.Descricao.Contains(term));
            }

            var descricoes = await query
                .Select(l => l.Descricao)
                .Distinct()
                .OrderBy(d => d)
                .Take(1000)
                .ToListAsync();

            return Json(descricoes);
        }

        [HttpGet]
        public async Task<IActionResult> ObterSugestaoDescricao(int contaId, string descricao)
        {
            if (string.IsNullOrWhiteSpace(descricao))
                return Json(new { success = false });

            var sugestao = await _conciliacaoService.ObterSugestaoPorDescricaoAsync(contaId, descricao);
            if (sugestao == null)
                return Json(new { success = false });

            return Json(new
            {
                success = true,
                categoriaId = sugestao.CategoriaId,
                categoriaNome = sugestao.CategoriaNome,
                tipo = (int)sugestao.Tipo
            });
        }

        private bool LancamentoExists(int id)
        {
            return _context.Lancamentos.Any(e => e.Id == id);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> VerificarDuplicados([FromBody] VerificarDuplicadosRequest request)
        {
            if (request == null || request.Lancamentos == null || !request.Lancamentos.Any())
            {
                return Json(new { success = true, resultados = new List<object>() });
            }

            var itens = request.Lancamentos.Select(l => new ItemExtratoDto
            {
                Data = l.Data,
                Valor = l.Valor,
                Tipo = (TipoLancamento)l.Tipo,
                Descricao = l.Descricao ?? string.Empty,
                FitIdOfx = l.FitIdOfx,
                ChaveOfx = l.ChaveOfx
            }).ToList();

            var resultados = await _conciliacaoService.VerificarDuplicadosAsync(request.ContaId, itens);

            return Json(new { success = true, resultados });
        }

        public async Task<IActionResult> CompararExtrato()
        {
            ViewBag.Categorias = new SelectList(await _context.Categorias.OrderBy(c => c.Nome).ToListAsync(), "Id", "Nome");
            ViewBag.Contas = new SelectList(await _context.Contas.Where(c => c.Ativa).OrderBy(c => c.Nome).ToListAsync(), "Id", "Nome");
            
            if (IsAjaxRequest)
                return PartialView();
                
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ProcessarComparacaoExtrato([FromBody] CompararExtratoRequest request)
        {
            if (request == null || request.Lancamentos == null || !request.Lancamentos.Any())
            {
                return Json(new { success = true, conciliados = new List<object>(), apenasExtrato = new List<object>(), apenasSistema = new List<object>(), totalExtrato = 0, totalSistemaNoPeriodo = 0 });
            }

            var itens = request.Lancamentos.Select(l => new ItemExtratoDto
            {
                Data = l.Data,
                Valor = l.Valor,
                Tipo = (TipoLancamento)l.Tipo,
                Descricao = l.Descricao ?? string.Empty,
                FitIdOfx = l.FitIdOfx,
                ChaveOfx = l.ChaveOfx
            }).ToList();

            var resultado = await _conciliacaoService.ProcessarComparacaoExtratoAsync(request.ContaId, itens);

            var conciliadosJson = resultado.Conciliados.Select(c => new
            {
                podeVincularOfx = c.PodeVincularOfx,
                extrato = new
                {
                    data = c.Extrato.Data.ToString("yyyy-MM-dd"),
                    descricao = c.Extrato.Descricao,
                    valor = c.Extrato.Valor,
                    tipo = (int)c.Extrato.Tipo,
                    fitIdOfx = c.Extrato.FitIdOfx,
                    chaveOfx = c.Extrato.ChaveOfx
                },
                sistema = new
                {
                    id = c.Sistema.Id,
                    data = c.Sistema.Data.ToString("yyyy-MM-dd"),
                    descricao = c.Sistema.Descricao,
                    valor = c.Sistema.Valor,
                    tipo = (int)c.Sistema.Tipo,
                    categoriaNome = c.Sistema.CategoriaNome,
                    fitIdOfx = c.Sistema.FitIdOfx,
                    possuiOfx = c.Sistema.PossuiOfx
                }
            }).ToList();

            var apenasExtratoJson = resultado.ApenasExtrato.Select(e => new
            {
                data = e.Data.ToString("yyyy-MM-dd"),
                descricao = e.Descricao,
                valor = e.Valor,
                tipo = (int)e.Tipo,
                fitIdOfx = e.FitIdOfx,
                chaveOfx = e.ChaveOfx
            }).ToList();

            var apenasSistemaJson = resultado.ApenasSistema.Select(s => new
            {
                id = s.Id,
                data = s.Data.ToString("yyyy-MM-dd"),
                descricao = s.Descricao,
                valor = s.Valor,
                tipo = (int)s.Tipo,
                categoriaNome = s.CategoriaNome,
                possuiOfx = s.PossuiOfx
            }).ToList();

            return Json(new
            {
                success = true,
                conciliados = conciliadosJson,
                apenasExtrato = apenasExtratoJson,
                apenasSistema = apenasSistemaJson,
                totalExtrato = resultado.TotalExtrato,
                totalSistemaNoPeriodo = resultado.TotalSistemaNoPeriodo
            });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> VincularIdentificadoresOfx([FromBody] List<VinculoOfxItemDto> itens)
        {
            if (itens == null || !itens.Any())
                return Json(new { success = false, message = "Nenhum item selecionado para vincular." });

            var ids = itens.Select(i => i.LancamentoId).Distinct().ToList();
            var lancamentos = await _context.Lancamentos
                .Where(l => ids.Contains(l.Id))
                .ToListAsync();

            var porId = lancamentos.ToDictionary(l => l.Id);
            int vinculados = 0;

            foreach (var item in itens)
            {
                if (!porId.TryGetValue(item.LancamentoId, out var l)) continue;
                if (!string.IsNullOrWhiteSpace(l.ChaveOfx)) continue;
                if (string.IsNullOrWhiteSpace(item.ChaveOfx) && string.IsNullOrWhiteSpace(item.FitIdOfx)) continue;

                l.FitIdOfx = string.IsNullOrWhiteSpace(item.FitIdOfx)
                    ? null
                    : (item.FitIdOfx.Length > 150 ? item.FitIdOfx[..150] : item.FitIdOfx);
                l.ChaveOfx = string.IsNullOrWhiteSpace(item.ChaveOfx)
                    ? null
                    : (item.ChaveOfx.Length > 400 ? item.ChaveOfx[..400] : item.ChaveOfx);
                vinculados++;
            }

            if (vinculados > 0)
                await _context.SaveChangesAsync();

            return Json(new
            {
                success = true,
                vinculados,
                message = $"{vinculados} lançamento(s) autenticado(s) com o identificador do OFX!"
            });
        }
    }

    public class VerificarDuplicadosRequest
    {
        public int ContaId { get; set; }
        public List<LancamentoImportacaoDto> Lancamentos { get; set; } = new();
    }

    public class LancamentoImportacaoDto
    {
        public DateTime Data { get; set; }
        public decimal Valor { get; set; }
        public int Tipo { get; set; }
        public string? Descricao { get; set; }
        public string? FitIdOfx { get; set; }
        public string? ChaveOfx { get; set; }
    }

    public class CompararExtratoRequest
    {
        public int ContaId { get; set; }
        public List<LancamentoComparacaoItemDto> Lancamentos { get; set; } = new();
    }

    public class LancamentoComparacaoItemDto
    {
        public DateTime Data { get; set; }
        public decimal Valor { get; set; }
        public int Tipo { get; set; }
        public string Descricao { get; set; } = string.Empty;
        public string? FitIdOfx { get; set; }
        public string? ChaveOfx { get; set; }
    }

    public class VinculoOfxItemDto
    {
        public int LancamentoId { get; set; }
        public string? FitIdOfx { get; set; }
        public string? ChaveOfx { get; set; }
    }
}


