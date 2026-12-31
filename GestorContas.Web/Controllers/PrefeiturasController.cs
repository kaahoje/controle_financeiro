using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using GestorContas.Web.Data;
using GestorContas.Web.Models;
using GestorContas.Web.Models.ViewModels;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;

namespace GestorContas.Web.Controllers
{
    public class PrefeiturasController : Controller
    {
        private readonly AppDbContext _context;
        private readonly string _pastaNotasFiscais;
        private readonly string _pastaNotasEspelhoLocal;
        private const string PastaNotasFiscaisPadrao = @"G:\Meu Drive\MEI\Clientes\WM Tecnologia\Notas";

        public PrefeiturasController(AppDbContext context, IConfiguration configuration, IWebHostEnvironment env)
        {
            _context = context;
            _pastaNotasFiscais = configuration["Armazenamento:PastaNotasFiscais"] ?? PastaNotasFiscaisPadrao;
            _pastaNotasEspelhoLocal = configuration["Armazenamento:PastaNotasEspelhoLocal"]
                ?? Path.Combine(env.ContentRootPath, "NotasMei");
        }

        private async Task<string?> SalvarArquivoNotaFiscalAsync(IFormFile? arquivo, int? ano = null)
        {
            if (arquivo == null || arquivo.Length == 0)
                return null;

            var anoPasta = (ano.HasValue && ano.Value > 2000) ? ano.Value.ToString() : DateTime.Today.Year.ToString();
            var nomeOriginal = Path.GetFileName(arquivo.FileName);
            var invalidChars = Path.GetInvalidFileNameChars();
            var nomeSeguro = string.Concat(nomeOriginal.Select(c => invalidChars.Contains(c) ? '_' : c)).Trim();
            if (string.IsNullOrWhiteSpace(nomeSeguro))
                nomeSeguro = $"NFSe_{DateTime.Now:yyyyMMdd_HHmmss}.pdf";

            using var ms = new MemoryStream();
            await arquivo.CopyToAsync(ms);
            var bytes = ms.ToArray();

            var pastaEspelho = Path.Combine(_pastaNotasEspelhoLocal, anoPasta);
            Directory.CreateDirectory(pastaEspelho);
            await System.IO.File.WriteAllBytesAsync(Path.Combine(pastaEspelho, nomeSeguro), bytes);

            try
            {
                var pastaGDrive = Path.Combine(_pastaNotasFiscais, anoPasta);
                Directory.CreateDirectory(pastaGDrive);
                await System.IO.File.WriteAllBytesAsync(Path.Combine(pastaGDrive, nomeSeguro), bytes);
            }
            catch
            {
                // Sincronizado pela tarefa agendada caso o AppPool do IIS não tenha acesso direto ao volume G:
            }

            return $"{anoPasta}/{nomeSeguro}";
        }

        private static string? TentarResolverEmBase(string pastaBase, string arquivoRelativo)
        {
            if (string.IsNullOrWhiteSpace(pastaBase))
                return null;

            try
            {
                var baseDir = Path.GetFullPath(pastaBase).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                var relativoNormalizado = arquivoRelativo.Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
                var caminhoCompleto = Path.GetFullPath(Path.Combine(pastaBase, relativoNormalizado));

                if (!caminhoCompleto.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase))
                    return null;

                return System.IO.File.Exists(caminhoCompleto) ? caminhoCompleto : null;
            }
            catch
            {
                return null;
            }
        }

        private string? ResolverCaminhoNotaFiscal(string? arquivoRelativo)
        {
            if (string.IsNullOrWhiteSpace(arquivoRelativo))
                return null;

            return TentarResolverEmBase(_pastaNotasFiscais, arquivoRelativo)
                ?? TentarResolverEmBase(_pastaNotasEspelhoLocal, arquivoRelativo);
        }

        private static string ObterContentTypeNota(string caminhoArquivo) =>
            Path.GetExtension(caminhoArquivo).ToLowerInvariant() switch
            {
                ".pdf" => "application/pdf",
                ".xml" => "application/xml",
                ".png" => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                _ => "application/octet-stream"
            };

        private static DateTime? ExtrairDataDoNomeArquivo(string? nomeArquivo)
        {
            if (string.IsNullOrWhiteSpace(nomeArquivo))
                return null;

            var m = System.Text.RegularExpressions.Regex.Match(nomeArquivo, @"\b(\d{2})[-_](\d{2})[-_](20\d{2})\b");
            if (m.Success
                && int.TryParse(m.Groups[1].Value, out var dia)
                && int.TryParse(m.Groups[2].Value, out var mes)
                && int.TryParse(m.Groups[3].Value, out var ano)
                && dia >= 1 && dia <= 31 && mes >= 1 && mes <= 12)
            {
                try { return new DateTime(ano, mes, dia); } catch { }
            }

            return null;
        }

        private bool IsAjaxRequest => Request.Headers["X-Requested-With"] == "XMLHttpRequest";

        // GET: Prefeituras
        public async Task<IActionResult> Index(int? mes, int? ano, string? busca, bool? tipo, int? clienteId)
        {
            var dataAtual = DateTime.Today;
            var mesSelecionado = mes ?? dataAtual.Month;
            var anoSelecionado = ano ?? dataAtual.Year;

            ViewBag.MesSelecionado = mesSelecionado;
            ViewBag.AnoSelecionado = anoSelecionado;
            ViewBag.Busca = busca;
            ViewBag.Tipo = tipo;
            ViewBag.ClienteId = clienteId;
            ViewBag.Clientes = await _context.Clientes.AsNoTracking().OrderBy(c => c.Nome).ToListAsync();

            ViewBag.Meses = Enumerable.Range(1, 12)
                .Select(m => new { Id = m, Nome = new DateTime(2000, m, 1).ToString("MMMM") })
                .ToList();
            ViewBag.Anos = Enumerable.Range(DateTime.Today.Year - 10, 15).ToList();

            // Base query for all calculations
            var baseQuery = _context.Prefeituras.Include(p => p.Cliente).AsNoTracking();

            // 1. Totalizadores Cumulativos (Até o fim do período selecionado)
            var queryTotalizador = baseQuery.AsQueryable();

            if (anoSelecionado > 0 && mesSelecionado > 0)
            {
                var dataCorte = new DateTime(anoSelecionado, mesSelecionado, 1).AddMonths(1);
                queryTotalizador = queryTotalizador.Where(p => p.VencimentoDaParcela < dataCorte);
            }
            else if (anoSelecionado > 0)
            {
                var dataCorte = new DateTime(anoSelecionado + 1, 1, 1);
                queryTotalizador = queryTotalizador.Where(p => p.VencimentoDaParcela < dataCorte);
            }

            ViewBag.TotalRecebimentos = (decimal)await queryTotalizador.Where(p => p.Entrada == true).SumAsync(p => (double)(p.Valor ?? 0));
            ViewBag.TotalPagamentos = (decimal)await queryTotalizador.Where(p => p.Entrada == false).SumAsync(p => (double)(p.Valor ?? 0));
            ViewBag.SaldoMes = (decimal)ViewBag.TotalRecebimentos - (decimal)ViewBag.TotalPagamentos;

            ViewBag.TotalRecebimentosCliente = (decimal)await queryTotalizador.Where(p => p.Entrada == true && p.RecebidoEfetivamente == true).SumAsync(p => (double)(p.Valor ?? 0));
            ViewBag.SaldoRecebidoCliente = (decimal)ViewBag.TotalRecebimentosCliente - (decimal)ViewBag.TotalPagamentos;

            // 2. Query do Grid (Filtrada pelo mês/ano selecionados e filtros de busca)
            var gridQuery = baseQuery.AsQueryable();

            if (mesSelecionado > 0 && anoSelecionado > 0)
            {
                gridQuery = gridQuery.Where(p => p.VencimentoDaParcela.HasValue &&
                                           p.VencimentoDaParcela.Value.Month == mesSelecionado &&
                                           p.VencimentoDaParcela.Value.Year == anoSelecionado);
            }
            else if (mesSelecionado > 0)
            {
                gridQuery = gridQuery.Where(p => p.VencimentoDaParcela.HasValue &&
                                           p.VencimentoDaParcela.Value.Month == mesSelecionado);
            }
            else if (anoSelecionado > 0)
            {
                gridQuery = gridQuery.Where(p => p.VencimentoDaParcela.HasValue &&
                                           p.VencimentoDaParcela.Value.Year == anoSelecionado);
            }

            if (!string.IsNullOrWhiteSpace(busca))
            {
                var termo = busca.Trim();
                gridQuery = gridQuery.Where(p => p.Descricao != null && EF.Functions.Like(p.Descricao, $"%{termo}%"));
            }

            if (tipo.HasValue)
            {
                gridQuery = gridQuery.Where(p => p.Entrada == tipo.Value);
            }

            if (clienteId.HasValue)
            {
                gridQuery = gridQuery.Where(p => p.ClienteId == clienteId.Value);
            }

            var prefeiturasList = await gridQuery.OrderByDescending(p => p.Entrada).ThenBy(p => p.VencimentoDaParcela).ToListAsync();

            if (IsAjaxRequest)
                return PartialView("_GridPrefeituras", prefeiturasList);

            return View(prefeiturasList);
        }

        // GET: Prefeituras/Create
        public async Task<IActionResult> Create()
        {
            ViewBag.Clientes = await _context.Clientes.AsNoTracking().Where(c => c.Ativo).OrderBy(c => c.Nome).ToListAsync();
            var model = new Prefeitura { ConsiderarNoFaturamentoMei = true };
            if (IsAjaxRequest)
                return PartialView(model);

            return View(model);
        }

        // POST: Prefeituras/Create
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("Id,Descricao,Valor,Entrada,VencimentoDaParcela,ConsiderarNoFaturamentoMei,RecebidoEfetivamente,DataRecebimentoEfetivo,ClienteId")] Prefeitura prefeitura, IFormFile? arquivoNotaFiscal)
        {
            prefeitura.Data = DateTime.Now; // Data de auditoria: data do cadastro
            var clienteContabilizaMei = !prefeitura.Entrada && prefeitura.ClienteId.HasValue
                && await _context.Clientes.AsNoTracking()
                    .AnyAsync(c => c.Id == prefeitura.ClienteId.Value && c.ContabilizarNoMei);
            prefeitura.ConsiderarNoFaturamentoMei = clienteContabilizaMei && prefeitura.ConsiderarNoFaturamentoMei;
            prefeitura.RecebidoEfetivamente = prefeitura.Entrada && prefeitura.RecebidoEfetivamente;
            if (prefeitura.Entrada)
            {
                prefeitura.DataRecebimentoEfetivo = prefeitura.RecebidoEfetivamente ? DateTime.Today : null;
            }

            if (ModelState.IsValid)
            {
                var nomeArquivo = await SalvarArquivoNotaFiscalAsync(arquivoNotaFiscal, prefeitura.VencimentoDaParcela?.Year);
                if (!string.IsNullOrWhiteSpace(nomeArquivo))
                {
                    prefeitura.ArquivoNotaFiscal = nomeArquivo;
                    prefeitura.NotaFiscalEmitida = true;
                    prefeitura.DataEmissaoNota = ExtrairDataDoNomeArquivo(arquivoNotaFiscal?.FileName) ?? DateTime.Today;
                }

                _context.Add(prefeitura);
                await _context.SaveChangesAsync();
                TempData["MensagemSucesso"] = "Registro salvo com sucesso!";

                if (IsAjaxRequest)
                    return Json(new { success = true });

                return RedirectToAction(nameof(Index));
            }

            ViewBag.Clientes = await _context.Clientes.AsNoTracking().Where(c => c.Ativo).OrderBy(c => c.Nome).ToListAsync();
            if (IsAjaxRequest)
                return PartialView(prefeitura);

            return View(prefeitura);
        }

        // GET: Prefeituras/Edit/5
        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null) return NotFound();

            var prefeitura = await _context.Prefeituras.FindAsync(id);
            if (prefeitura == null) return NotFound();

            ViewBag.Clientes = await _context.Clientes.AsNoTracking().OrderBy(c => c.Nome).ToListAsync();
            if (IsAjaxRequest)
                return PartialView(prefeitura);

            return View(prefeitura);
        }

        // POST: Prefeituras/Edit/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, [Bind("Id,Descricao,Valor,Entrada,VencimentoDaParcela,ConsiderarNoFaturamentoMei,RecebidoEfetivamente,DataRecebimentoEfetivo,ClienteId")] Prefeitura prefeitura, IFormFile? arquivoNotaFiscal)
        {
            if (id != prefeitura.Id) return NotFound();

            if (ModelState.IsValid)
            {
                try
                {
                    // Recuperar dados originais de auditoria e metadados fiscais gerenciados pela tela /Mei
                    var original = await _context.Prefeituras.AsNoTracking()
                        .FirstOrDefaultAsync(p => p.Id == id);

                    var clienteContabilizaMei = !prefeitura.Entrada && prefeitura.ClienteId.HasValue
                        && await _context.Clientes.AsNoTracking()
                            .AnyAsync(c => c.Id == prefeitura.ClienteId.Value && c.ContabilizarNoMei);
                    prefeitura.ConsiderarNoFaturamentoMei = clienteContabilizaMei && prefeitura.ConsiderarNoFaturamentoMei;

                    if (original != null)
                    {
                        prefeitura.Data = original.Data;
                        prefeitura.NotaFiscalEmitida = original.NotaFiscalEmitida;
                        prefeitura.NumeroNotaFiscal = original.NumeroNotaFiscal;
                        prefeitura.DataEmissaoNota = original.DataEmissaoNota;
                        prefeitura.ArquivoNotaFiscal = original.ArquivoNotaFiscal;
                        prefeitura.RecebidoEfetivamente = prefeitura.Entrada && prefeitura.RecebidoEfetivamente;
                        if (prefeitura.Entrada)
                        {
                            prefeitura.DataRecebimentoEfetivo = prefeitura.RecebidoEfetivamente
                                ? (original.DataRecebimentoEfetivo ?? DateTime.Today)
                                : null;
                        }
                    }

                    var nomeArquivo = await SalvarArquivoNotaFiscalAsync(arquivoNotaFiscal, prefeitura.VencimentoDaParcela?.Year);
                    if (!string.IsNullOrWhiteSpace(nomeArquivo))
                    {
                        prefeitura.ArquivoNotaFiscal = nomeArquivo;
                        prefeitura.NotaFiscalEmitida = true;
                        prefeitura.DataEmissaoNota ??= ExtrairDataDoNomeArquivo(arquivoNotaFiscal?.FileName) ?? DateTime.Today;
                    }

                    _context.Update(prefeitura);
                    await _context.SaveChangesAsync();
                    TempData["MensagemSucesso"] = "Registro atualizado com sucesso!";
                }
                catch (DbUpdateConcurrencyException)
                {
                    if (!PrefeituraExists(prefeitura.Id)) return NotFound();
                    else throw;
                }

                if (IsAjaxRequest)
                    return Json(new { success = true });

                return RedirectToAction(nameof(Index));
            }

            ViewBag.Clientes = await _context.Clientes.AsNoTracking().OrderBy(c => c.Nome).ToListAsync();
            if (IsAjaxRequest)
                return PartialView(prefeitura);

            return View(prefeitura);
        }

        // GET: Prefeituras/Delete/5
        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null) return NotFound();

            var prefeitura = await _context.Prefeituras.FindAsync(id);
            if (prefeitura == null) return NotFound();

            if (IsAjaxRequest)
                return PartialView(prefeitura);

            return View(prefeitura);
        }

        // POST: Prefeituras/Delete/5
        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var prefeitura = await _context.Prefeituras.FindAsync(id);
            if (prefeitura != null)
            {
                _context.Prefeituras.Remove(prefeitura);
                await _context.SaveChangesAsync();
                TempData["MensagemSucesso"] = "Registro excluído com sucesso!";
            }

            if (IsAjaxRequest)
                return Json(new { success = true });

            return RedirectToAction(nameof(Index));
        }

        // POST: Prefeituras/Replicate/5
        [HttpPost]
        public async Task<IActionResult> Replicate(int id)
        {
            var original = await _context.Prefeituras.FindAsync(id);
            if (original == null) return NotFound();

            var copia = new Prefeitura
            {
                Descricao = original.Descricao,
                Valor = original.Valor,
                Entrada = original.Entrada,
                ClienteId = original.ClienteId,
                ConsiderarNoFaturamentoMei = !original.Entrada && original.ConsiderarNoFaturamentoMei,
                NotaFiscalEmitida = false,
                NumeroNotaFiscal = null,
                DataEmissaoNota = null,
                RecebidoEfetivamente = false,
                DataRecebimentoEfetivo = null,
                Data = DateTime.Now, // Nova data de auditoria para a cópia
                VencimentoDaParcela = original.VencimentoDaParcela?.AddMonths(1)
            };

            _context.Prefeituras.Add(copia);
            await _context.SaveChangesAsync();

            TempData["MensagemSucesso"] = $"Cópia realizada para o mês {copia.VencimentoDaParcela?.Month}/{copia.VencimentoDaParcela?.Year}!";

            if (IsAjaxRequest)
                return Json(new { success = true });

            return RedirectToAction(nameof(Index));
        }

        // GET: Prefeituras/VisualizarNotaFiscal/5
        public async Task<IActionResult> VisualizarNotaFiscal(int id)
        {
            var prefeitura = await _context.Prefeituras.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
            var caminhoCompleto = ResolverCaminhoNotaFiscal(prefeitura?.ArquivoNotaFiscal);
            if (caminhoCompleto == null)
                return NotFound("Arquivo da nota fiscal não encontrado.");

            var contentType = ObterContentTypeNota(caminhoCompleto);
            Response.Headers["Content-Disposition"] = $"inline; filename=\"{Path.GetFileName(caminhoCompleto)}\"";
            return PhysicalFile(caminhoCompleto, contentType);
        }

        // GET: Prefeituras/BaixarNotaFiscal/5
        public async Task<IActionResult> BaixarNotaFiscal(int id)
        {
            var prefeitura = await _context.Prefeituras.AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
            var caminhoCompleto = ResolverCaminhoNotaFiscal(prefeitura?.ArquivoNotaFiscal);
            if (caminhoCompleto == null)
                return NotFound("Arquivo da nota fiscal não encontrado.");

            return PhysicalFile(caminhoCompleto, ObterContentTypeNota(caminhoCompleto), Path.GetFileName(caminhoCompleto));
        }

        // GET: Prefeituras/EmpacotadorNotas
        public async Task<IActionResult> EmpacotadorNotas()
        {
            var registros = await _context.Prefeituras.AsNoTracking()
                .Include(p => p.Cliente)
                .Where(p => !p.Entrada && ((p.ConsiderarNoFaturamentoMei && p.Cliente != null && p.Cliente.ContabilizarNoMei) || !string.IsNullOrWhiteSpace(p.ArquivoNotaFiscal)))
                .ToListAsync();

            var itens = registros
                .Select(p =>
                {
                    var caminhoFisico = ResolverCaminhoNotaFiscal(p.ArquivoNotaFiscal);
                    var existe = caminhoFisico != null;
                    string? alerta = null;
                    if (string.IsNullOrWhiteSpace(p.ArquivoNotaFiscal))
                        alerta = "Sem nota fiscal anexada ao recebimento";
                    else if (!existe)
                        alerta = $"Arquivo não encontrado no diretório ({p.ArquivoNotaFiscal})";

                    var dtReceb = Services.Mei.MeiObrigacoesService.ObterDataCompetenciaMei(p);

                    return new ItemEmpacotadorNotaDto
                    {
                        Id = p.Id,
                        ClienteNome = p.Cliente?.Nome ?? "Sem cliente",
                        Descricao = p.Descricao ?? "-",
                        Valor = p.Valor ?? 0m,
                        DataVencimento = p.VencimentoDaParcela,
                        DataRecebimento = dtReceb,
                        NumeroNotaFiscal = p.NumeroNotaFiscal,
                        ArquivoNotaFiscal = p.ArquivoNotaFiscal,
                        ArquivoExisteFisicamente = existe,
                        MotivoAlerta = alerta
                    };
                })
                .OrderByDescending(i => i.DataRecebimento ?? i.DataVencimento ?? DateTime.MinValue)
                .ThenByDescending(i => i.Id)
                .ToList();

            return PartialView("EmpacotadorNotas", itens);
        }

        // POST: Prefeituras/GerarZipNotas
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GerarZipNotas([FromForm] int[] ids)
        {
            if (ids == null || ids.Length == 0)
                return BadRequest("Selecione pelo menos uma nota fiscal para empacotar.");

            var registros = await _context.Prefeituras.AsNoTracking()
                .Where(p => ids.Contains(p.Id))
                .ToListAsync();

            var caminhosUnicos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var nomesNoZip = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var arquivosParaZip = new List<(string CaminhoFisico, string NomeNoZip)>();

            foreach (var reg in registros)
            {
                var caminho = ResolverCaminhoNotaFiscal(reg.ArquivoNotaFiscal);
                if (caminho == null || !caminhosUnicos.Add(caminho))
                    continue;

                var nomeBase = Path.GetFileName(caminho);
                var nomeFinal = nomeBase;
                if (!nomesNoZip.Add(nomeFinal))
                {
                    var ext = Path.GetExtension(nomeBase);
                    var semExt = Path.GetFileNameWithoutExtension(nomeBase);
                    nomeFinal = $"{semExt}_{reg.Id}{ext}";
                    nomesNoZip.Add(nomeFinal);
                }

                arquivosParaZip.Add((caminho, nomeFinal));
            }

            if (!arquivosParaZip.Any())
                return BadRequest("Nenhum arquivo físico válido foi encontrado para os itens selecionados.");

            using var ms = new MemoryStream();
            using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            {
                foreach (var (caminhoFisico, nomeNoZip) in arquivosParaZip)
                {
                    var entry = zip.CreateEntry(nomeNoZip, CompressionLevel.Optimal);
                    await using var entryStream = entry.Open();
                    await using var fileStream = new FileStream(caminhoFisico, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
                    await fileStream.CopyToAsync(entryStream);
                }
            }

            var zipFileName = $"NotasFiscais_{DateTime.Now:yyyyMMdd_HHmm}.zip";
            return File(ms.ToArray(), "application/zip", zipFileName);
        }

        // POST: Prefeituras/ToggleRecebido/5
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleRecebido(int id)
        {
            var prefeitura = await _context.Prefeituras.FindAsync(id);
            if (prefeitura == null) return NotFound();

            if (prefeitura.Entrada)
            {
                prefeitura.RecebidoEfetivamente = !prefeitura.RecebidoEfetivamente;
                prefeitura.DataRecebimentoEfetivo = prefeitura.RecebidoEfetivamente ? DateTime.Today : null;
                await _context.SaveChangesAsync();
            }

            if (IsAjaxRequest)
                return Json(new { success = true, recebido = prefeitura.RecebidoEfetivamente });

            return RedirectToAction(nameof(Index));
        }

        // POST: Prefeituras/ToggleRecebidoTodos
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ToggleRecebidoTodos(int? mes, int? ano, string? busca, bool? tipo, int? clienteId, bool marcar)
        {
            var dataAtual = DateTime.Today;
            var mesSelecionado = mes ?? dataAtual.Month;
            var anoSelecionado = ano ?? dataAtual.Year;

            var query = _context.Prefeituras.Where(p => p.Entrada == true);

            if (mesSelecionado > 0 && anoSelecionado > 0)
            {
                query = query.Where(p => p.VencimentoDaParcela.HasValue &&
                                         p.VencimentoDaParcela.Value.Month == mesSelecionado &&
                                         p.VencimentoDaParcela.Value.Year == anoSelecionado);
            }
            else if (mesSelecionado > 0)
            {
                query = query.Where(p => p.VencimentoDaParcela.HasValue &&
                                         p.VencimentoDaParcela.Value.Month == mesSelecionado);
            }
            else if (anoSelecionado > 0)
            {
                query = query.Where(p => p.VencimentoDaParcela.HasValue &&
                                         p.VencimentoDaParcela.Value.Year == anoSelecionado);
            }

            if (!string.IsNullOrWhiteSpace(busca))
            {
                var termo = busca.Trim();
                query = query.Where(p => p.Descricao != null && EF.Functions.Like(p.Descricao, $"%{termo}%"));
            }

            if (tipo.HasValue && tipo.Value == false)
            {
                query = query.Where(p => false);
            }

            if (clienteId.HasValue)
            {
                query = query.Where(p => p.ClienteId == clienteId.Value);
            }

            var itens = await query.ToListAsync();
            foreach (var item in itens)
            {
                item.RecebidoEfetivamente = marcar;
                item.DataRecebimentoEfetivo = marcar ? (item.DataRecebimentoEfetivo ?? DateTime.Today) : null;
            }

            if (itens.Count > 0)
            {
                await _context.SaveChangesAsync();
            }

            if (IsAjaxRequest)
                return Json(new { success = true, atualizados = itens.Count });

            return RedirectToAction(nameof(Index), new { mes = mesSelecionado, ano = anoSelecionado, busca, tipo });
        }

        private bool PrefeituraExists(int id)
        {
            return _context.Prefeituras.Any(e => e.Id == id);
        }
    }
}
