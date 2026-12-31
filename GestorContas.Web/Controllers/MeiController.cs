using GestorContas.Web.Data;
using GestorContas.Web.Models.Mei;
using GestorContas.Web.Models.ViewModels;
using GestorContas.Web.Services.Mei;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace GestorContas.Web.Controllers
{
    public class MeiController : Controller
    {
        private readonly AppDbContext _context;
        private readonly IMeiObrigacoesService _meiService;
        private readonly string _pastaDeclaracoesMei;
        private readonly string _pastaDeclaracoesEspelhoLocal;
        private const string PastaDeclaracoesPadrao = @"G:\Meu Drive\MEI\Declarações";

        public MeiController(AppDbContext context, IMeiObrigacoesService meiService, IConfiguration configuration, IWebHostEnvironment env)
        {
            _context = context;
            _meiService = meiService;
            _pastaDeclaracoesMei = configuration["Armazenamento:PastaDeclaracoesMei"] ?? PastaDeclaracoesPadrao;
            _pastaDeclaracoesEspelhoLocal = configuration["Armazenamento:PastaDeclaracoesEspelhoLocal"]
                ?? Path.Combine(env.ContentRootPath, "DeclaracoesMei");
        }

        private async Task<string?> SalvarArquivoReciboDasnAsync(IFormFile? arquivo, int anoCalendario)
        {
            if (arquivo == null || arquivo.Length == 0)
                return null;

            var nomeOriginal = Path.GetFileName(arquivo.FileName);
            var invalidChars = Path.GetInvalidFileNameChars();
            var nomeSeguro = string.Concat(nomeOriginal.Select(c => invalidChars.Contains(c) ? '_' : c)).Trim();
            if (string.IsNullOrWhiteSpace(nomeSeguro))
                nomeSeguro = $"DASNSIMEI-Recibo-{anoCalendario}.pdf";

            using var ms = new MemoryStream();
            await arquivo.CopyToAsync(ms);
            var bytes = ms.ToArray();

            Directory.CreateDirectory(_pastaDeclaracoesEspelhoLocal);
            await System.IO.File.WriteAllBytesAsync(Path.Combine(_pastaDeclaracoesEspelhoLocal, nomeSeguro), bytes);

            try
            {
                Directory.CreateDirectory(_pastaDeclaracoesMei);
                await System.IO.File.WriteAllBytesAsync(Path.Combine(_pastaDeclaracoesMei, nomeSeguro), bytes);
            }
            catch
            {
                // Fallback seguro quando o AppPool do IIS não tem acesso direto ao volume G:
            }

            return nomeSeguro;
        }

        private static string? TentarResolverArquivoEmBase(string pastaBase, string arquivoRelativo)
        {
            if (string.IsNullOrWhiteSpace(pastaBase) || string.IsNullOrWhiteSpace(arquivoRelativo))
                return null;

            try
            {
                var baseDir = Path.GetFullPath(pastaBase).TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar;
                var relativo = arquivoRelativo.Replace('/', Path.DirectorySeparatorChar).TrimStart(Path.DirectorySeparatorChar);
                var full = Path.GetFullPath(Path.Combine(pastaBase, relativo));
                if (!full.StartsWith(baseDir, StringComparison.OrdinalIgnoreCase))
                    return null;
                return System.IO.File.Exists(full) ? full : null;
            }
            catch
            {
                return null;
            }
        }

        private string? ResolverCaminhoReciboDasn(string? arquivo) =>
            string.IsNullOrWhiteSpace(arquivo)
                ? null
                : (TentarResolverArquivoEmBase(_pastaDeclaracoesMei, arquivo)
                   ?? TentarResolverArquivoEmBase(_pastaDeclaracoesEspelhoLocal, arquivo));

        private static string ObterContentTypeArquivo(string caminho) =>
            Path.GetExtension(caminho).ToLowerInvariant() switch
            {
                ".pdf" => "application/pdf",
                ".png" => "image/png",
                ".jpg" or ".jpeg" => "image/jpeg",
                _ => "application/octet-stream"
            };

        private bool IsAjaxRequest => Request.Headers["X-Requested-With"] == "XMLHttpRequest";

        // GET: /Mei
        public async Task<IActionResult> Index(int? mes, int? ano)
        {
            var hoje = DateTime.Today;
            var mesSelecionado = (mes.HasValue && mes.Value > 0) ? mes.Value : hoje.Month;
            var anoSelecionado = (ano.HasValue && ano.Value > 0) ? ano.Value : hoje.Year;

            ViewBag.MesSelecionado = mesSelecionado;
            ViewBag.AnoSelecionado = anoSelecionado;
            ViewBag.Meses = Enumerable.Range(1, 12)
                .Select(m => new { Id = m, Nome = new DateTime(2000, m, 1).ToString("MMMM") })
                .ToList();
            ViewBag.Anos = Enumerable.Range(hoje.Year - 5, 8).ToList();

            var painel = await _meiService.ConstruirPainelMeiAsync(mesSelecionado, anoSelecionado);

            if (IsAjaxRequest)
                return PartialView("_ConteudoMei", painel);

            return View(painel);
        }

        // GET: /Mei/RelatorioMei?mes=12&ano=2026
        public async Task<IActionResult> RelatorioMei(int? mes, int? ano)
        {
            var mesRef = (mes.HasValue && mes.Value > 0) ? mes.Value : DateTime.Today.Month;
            var anoRef = (ano.HasValue && ano.Value > 0) ? ano.Value : DateTime.Today.Year;
            var vm = await _meiService.ObterFormularioRelatorioAsync(mesRef, anoRef);

            if (IsAjaxRequest)
                return PartialView(vm);

            return View(vm);
        }

        // POST: /Mei/RelatorioMei
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RelatorioMei([Bind(Prefix = "Relatorio")] MeiRelatorioMensal model, bool concluir = false)
        {
            if (concluir)
                model.Status = StatusRelatorioMei.ConcluidoAssinado;

            var existente = await _context.MeiRelatoriosMensais
                .FirstOrDefaultAsync(r => r.Mes == model.Mes && r.Ano == model.Ano);

            if (existente == null)
            {
                model.DataAtualizacao = DateTime.Now;
                if (model.Status == StatusRelatorioMei.ConcluidoAssinado && !model.DataPreenchimento.HasValue)
                    model.DataPreenchimento = DateTime.Today;
                _context.MeiRelatoriosMensais.Add(model);
            }
            else
            {
                existente.ComercioSemNota = model.ComercioSemNota;
                existente.ComercioComNota = model.ComercioComNota;
                existente.IndustriaSemNota = model.IndustriaSemNota;
                existente.IndustriaComNota = model.IndustriaComNota;
                existente.ServicosSemNota = model.ServicosSemNota;
                existente.ServicosComNota = model.ServicosComNota;
                existente.LocalAssinatura = model.LocalAssinatura;
                existente.DataPreenchimento = model.DataPreenchimento ?? (model.Status == StatusRelatorioMei.ConcluidoAssinado ? DateTime.Today : existente.DataPreenchimento);
                existente.NotasComprasAnexadas = model.NotasComprasAnexadas;
                existente.NotasVendasServicosAnexadas = model.NotasVendasServicosAnexadas;
                existente.TotalDespesasComprovadasMes = model.TotalDespesasComprovadasMes;
                existente.Status = model.Status;
                existente.Observacoes = model.Observacoes;
                existente.DataAtualizacao = DateTime.Now;
            }

            await _context.SaveChangesAsync();

            var concluido = model.Status == StatusRelatorioMei.ConcluidoAssinado;
            await _meiService.SincronizarChecklistPorCodigoAsync(model.Mes, model.Ano, "RELATORIO_RECEITAS_MES", concluido);

            var mesSeguinte = new DateTime(model.Ano, model.Mes, 1).AddMonths(1);
            await _meiService.SincronizarChecklistPorCodigoAsync(mesSeguinte.Month, mesSeguinte.Year, "RELATORIO_COMP_ANTERIOR", concluido);

            if (model.NotasComprasAnexadas && model.NotasVendasServicosAnexadas)
            {
                await _meiService.SincronizarChecklistPorCodigoAsync(model.Mes, model.Ano, "ARQUIVAR_COMPROVANTES", true);
            }

            if (IsAjaxRequest)
                return Json(new { success = true, message = $"Relatório Mensal ({model.Mes:D2}/{model.Ano}) salvo com sucesso!" });

            TempData["MensagemSucesso"] = $"Relatório Mensal ({model.Mes:D2}/{model.Ano}) salvo com sucesso!";
            return RedirectToAction(nameof(Index), new { mes = model.Mes, ano = model.Ano });
        }

        // GET: /Mei/ImprimirRelatorioMei?mes=12&ano=2026
        public async Task<IActionResult> ImprimirRelatorioMei(int? mes, int? ano)
        {
            var mesRef = (mes.HasValue && mes.Value > 0) ? mes.Value : DateTime.Today.Month;
            var anoRef = (ano.HasValue && ano.Value > 0) ? ano.Value : DateTime.Today.Year;
            var vm = await _meiService.ObterDadosImpressaoRelatorioAsync(mesRef, anoRef);
            return View(vm);
        }

        // GET: /Mei/ImprimirRelatoriosLote?ano=2026&meses=1,2,3
        public async Task<IActionResult> ImprimirRelatoriosLote(int? ano, string? meses)
        {
            var anoRef = (ano.HasValue && ano.Value > 0) ? ano.Value : DateTime.Today.Year;
            var listaMeses = string.IsNullOrWhiteSpace(meses)
                ? Enumerable.Range(1, 12).ToList()
                : meses.Split(',', StringSplitOptions.RemoveEmptyEntries)
                    .Select(s => int.TryParse(s.Trim(), out var m) ? m : 0)
                    .Where(m => m >= 1 && m <= 12)
                    .Distinct()
                    .OrderBy(m => m)
                    .ToList();

            if (!listaMeses.Any())
                listaMeses = Enumerable.Range(1, 12).ToList();

            var relatorios = new List<RelatorioMeiImprimirViewModel>();
            foreach (var m in listaMeses)
            {
                relatorios.Add(await _meiService.ObterDadosImpressaoRelatorioAsync(m, anoRef));
            }

            return View("ImprimirRelatoriosLote", relatorios);
        }

        // GET: /Mei/ResumoAnualMei?ano=2026
        public async Task<IActionResult> ResumoAnualMei(int? ano)
        {
            var anoRef = (ano.HasValue && ano.Value > 0) ? ano.Value : DateTime.Today.Year;
            var vm = await _meiService.ObterResumoAnualAsync(anoRef);
            if (IsAjaxRequest)
                return PartialView(vm);
            return View(vm);
        }

        // GET: /Mei/DasMei?mesCompetencia=11&anoCompetencia=2026
        public async Task<IActionResult> DasMei(int? mesCompetencia, int? anoCompetencia)
        {
            var compPadrao = DateTime.Today.AddMonths(-1);
            var mesRef = (mesCompetencia.HasValue && mesCompetencia.Value > 0) ? mesCompetencia.Value : compPadrao.Month;
            var anoRef = (anoCompetencia.HasValue && anoCompetencia.Value > 0) ? anoCompetencia.Value : compPadrao.Year;

            var model = await _meiService.ObterOuCriarDasAsync(mesRef, anoRef);
            ViewBag.ConfiguracaoMei = await _meiService.ObterConfiguracaoAsync();

            if (IsAjaxRequest)
                return PartialView(model);

            return View(model);
        }

        // POST: /Mei/DasMei
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DasMei(MeiDasMensal model)
        {
            model.ValorTotal = model.ValorInss + model.ValorIcms + model.ValorIss + model.MultaJuros;
            if (model.Pago && !model.DataPagamento.HasValue)
                model.DataPagamento = DateTime.Today;

            var existente = await _context.MeiDasMensais
                .FirstOrDefaultAsync(d => d.MesCompetencia == model.MesCompetencia && d.AnoCompetencia == model.AnoCompetencia);

            if (existente == null)
            {
                model.DataAtualizacao = DateTime.Now;
                _context.MeiDasMensais.Add(model);
            }
            else
            {
                existente.DataVencimento = model.DataVencimento;
                existente.ValorInss = model.ValorInss;
                existente.ValorIcms = model.ValorIcms;
                existente.ValorIss = model.ValorIss;
                existente.MultaJuros = model.MultaJuros;
                existente.ValorTotal = model.ValorTotal;
                existente.Pago = model.Pago;
                existente.DataPagamento = model.DataPagamento;
                existente.CodigoDocumentoOuPix = model.CodigoDocumentoOuPix;
                existente.Observacoes = model.Observacoes;
                existente.LancamentoOrigemId = null;
                existente.DataAtualizacao = DateTime.Now;
            }

            await _context.SaveChangesAsync();

            var mesVenc = new DateTime(model.AnoCompetencia, model.MesCompetencia, 1).AddMonths(1);
            await _meiService.SincronizarChecklistPorCodigoAsync(mesVenc.Month, mesVenc.Year, "PAGAMENTO_DAS", model.Pago);

            if (IsAjaxRequest)
                return Json(new { success = true, message = $"Guia DAS ({model.MesCompetencia:D2}/{model.AnoCompetencia}) atualizada!" });

            TempData["MensagemSucesso"] = $"Guia DAS ({model.MesCompetencia:D2}/{model.AnoCompetencia}) atualizada!";
            return RedirectToAction(nameof(Index), new { mes = mesVenc.Month, ano = mesVenc.Year });
        }

        // GET: /Mei/NotasFiscaisMes?mes=12&ano=2026
        public async Task<IActionResult> NotasFiscaisMes(int? mes, int? ano)
        {
            var mesRef = (mes.HasValue && mes.Value > 0) ? mes.Value : DateTime.Today.Month;
            var anoRef = (ano.HasValue && ano.Value > 0) ? ano.Value : DateTime.Today.Year;
            var vm = await _meiService.ObterNotasFiscaisMesAsync(mesRef, anoRef);

            if (IsAjaxRequest)
                return PartialView(vm);

            return View(vm);
        }

        // POST: /Mei/NotasFiscaisMes
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> NotasFiscaisMes(NotasFiscaisMesViewModel model)
        {
            if (model.Itens != null && model.Itens.Any())
            {
                var ids = model.Itens.Select(i => i.Id).ToList();
                var registros = await _context.Prefeituras
                    .Include(p => p.Cliente)
                    .Where(p => ids.Contains(p.Id))
                    .ToListAsync();

                foreach (var item in model.Itens)
                {
                    var reg = registros.FirstOrDefault(r => r.Id == item.Id);
                    if (reg == null) continue;

                    reg.ConsiderarNoFaturamentoMei = item.ConsiderarNoFaturamentoMei;
                    reg.NotaFiscalEmitida = item.NotaFiscalEmitida;
                    reg.NumeroNotaFiscal = string.IsNullOrWhiteSpace(item.NumeroNotaFiscal) ? null : item.NumeroNotaFiscal.Trim();
                    reg.DataEmissaoNota = item.NotaFiscalEmitida ? (item.DataEmissaoNota ?? DateTime.Today) : item.DataEmissaoNota;
                    reg.RecebidoEfetivamente = item.RecebidoEfetivamente;
                    reg.DataRecebimentoEfetivo = item.RecebidoEfetivamente ? (item.DataRecebimentoEfetivo ?? DateTime.Today) : item.DataRecebimentoEfetivo;
                }

                await _context.SaveChangesAsync();

                var itensMei = registros
                    .Where(r => !r.Entrada && r.ConsiderarNoFaturamentoMei && r.Cliente != null && r.Cliente.ContabilizarNoMei)
                    .ToList();
                var todasEmitidas = itensMei.Count > 0 && itensMei.All(r => r.NotaFiscalEmitida);
                await _meiService.SincronizarChecklistPorCodigoAsync(model.Mes, model.Ano, "NFSE_PREFEITURAS", todasEmitidas);
            }

            if (IsAjaxRequest)
                return Json(new { success = true, message = $"NFS-e e recebimentos de {model.Mes:D2}/{model.Ano} atualizados!" });

            TempData["MensagemSucesso"] = $"NFS-e e recebimentos de {model.Mes:D2}/{model.Ano} atualizados!";
            return RedirectToAction(nameof(Index), new { mes = model.Mes, ano = model.Ano });
        }

        // GET: /Mei/DeclaracaoAnualMei?anoCalendario=2025
        public async Task<IActionResult> DeclaracaoAnualMei(int? anoCalendario)
        {
            var anoRef = (anoCalendario.HasValue && anoCalendario.Value > 0) ? anoCalendario.Value : DateTime.Today.Year - 1;
            var vm = await _meiService.ObterFormularioDeclaracaoAnualAsync(anoRef);

            if (IsAjaxRequest)
                return PartialView(vm);

            return View(vm);
        }

        // POST: /Mei/DeclaracaoAnualMei
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeclaracaoAnualMei([Bind(Prefix = "Declaracao")] MeiDeclaracaoAnual model, IFormFile? arquivoRecibo)
        {
            model.ReceitaTotal = model.ReceitaComercioIndustria + model.ReceitaServicos;
            if (model.Transmitida && !model.DataTransmissao.HasValue)
                model.DataTransmissao = DateTime.Today;

            var nomeArquivo = await SalvarArquivoReciboDasnAsync(arquivoRecibo, model.AnoCalendario);
            if (!string.IsNullOrWhiteSpace(nomeArquivo))
            {
                model.ArquivoRecibo = nomeArquivo;
                model.Transmitida = true;
                model.DataTransmissao ??= DateTime.Today;
            }

            var existente = await _context.MeiDeclaracoesAnuais
                .FirstOrDefaultAsync(d => d.AnoCalendario == model.AnoCalendario);

            if (existente == null)
            {
                model.DataAtualizacao = DateTime.Now;
                _context.MeiDeclaracoesAnuais.Add(model);
            }
            else
            {
                existente.ReceitaComercioIndustria = model.ReceitaComercioIndustria;
                existente.ReceitaServicos = model.ReceitaServicos;
                existente.ReceitaTotal = model.ReceitaTotal;
                existente.DespesasComprovadasAno = model.DespesasComprovadasAno;
                existente.TeveEmpregado = model.TeveEmpregado;
                existente.Retificadora = model.Retificadora;
                existente.Transmitida = model.Transmitida;
                existente.DataTransmissao = model.DataTransmissao;
                existente.NumeroRecibo = model.NumeroRecibo;
                existente.ValorDasExcesso = model.ValorDasExcesso;
                existente.Observacoes = model.Observacoes;
                if (!string.IsNullOrWhiteSpace(nomeArquivo))
                    existente.ArquivoRecibo = nomeArquivo;
                existente.DataAtualizacao = DateTime.Now;
            }

            await _context.SaveChangesAsync();

            var anoEntrega = model.AnoCalendario + 1;
            for (int m = 1; m <= 12; m++)
            {
                await _meiService.SincronizarChecklistPorCodigoAsync(m, anoEntrega, "DASN_SIMEI", model.Transmitida);
            }

            if (IsAjaxRequest)
                return Json(new { success = true, message = $"DASN-SIMEI {model.AnoCalendario} salva com sucesso!" });

            TempData["MensagemSucesso"] = $"DASN-SIMEI {model.AnoCalendario} salva com sucesso!";
            return RedirectToAction(nameof(Index));
        }

        // GET: /Mei/VisualizarReciboDasn/5
        public async Task<IActionResult> VisualizarReciboDasn(int id)
        {
            var decl = await _context.MeiDeclaracoesAnuais.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id);
            var caminho = ResolverCaminhoReciboDasn(decl?.ArquivoRecibo);
            if (caminho == null)
                return NotFound("Arquivo do recibo da DASN-SIMEI não encontrado.");

            Response.Headers["Content-Disposition"] = $"inline; filename=\"{Path.GetFileName(caminho)}\"";
            return PhysicalFile(caminho, ObterContentTypeArquivo(caminho));
        }

        // GET: /Mei/BaixarReciboDasn/5
        public async Task<IActionResult> BaixarReciboDasn(int id)
        {
            var decl = await _context.MeiDeclaracoesAnuais.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id);
            var caminho = ResolverCaminhoReciboDasn(decl?.ArquivoRecibo);
            if (caminho == null)
                return NotFound("Arquivo do recibo da DASN-SIMEI não encontrado.");

            return PhysicalFile(caminho, ObterContentTypeArquivo(caminho), Path.GetFileName(caminho));
        }

        // GET: /Mei/CertidoesMei
        public async Task<IActionResult> CertidoesMei()
        {
            var lista = await _context.MeiCertidoesRegularidade
                .OrderBy(c => c.DataValidade ?? DateTime.MaxValue)
                .ThenBy(c => c.TipoDocumento)
                .ToListAsync();

            if (IsAjaxRequest)
                return PartialView(lista);

            return View(lista);
        }

        // POST: /Mei/SalvarCertidaoMei
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SalvarCertidaoMei(MeiCertidaoRegularidade model)
        {
            if (string.IsNullOrWhiteSpace(model.TipoDocumento))
                return Json(new { success = false, message = "Informe o tipo da certidão." });

            if (model.Id == 0)
            {
                model.DataAtualizacao = DateTime.Now;
                _context.MeiCertidoesRegularidade.Add(model);
            }
            else
            {
                var existente = await _context.MeiCertidoesRegularidade.FindAsync(model.Id);
                if (existente == null) return NotFound();

                existente.TipoDocumento = model.TipoDocumento;
                existente.OrgaoEmissor = model.OrgaoEmissor;
                existente.CodigoControle = model.CodigoControle;
                existente.DataEmissao = model.DataEmissao;
                existente.DataValidade = model.DataValidade;
                existente.UrlPortalEmissao = model.UrlPortalEmissao;
                existente.Observacoes = model.Observacoes;
                existente.MonitorarValidade = model.MonitorarValidade;
                existente.DataAtualizacao = DateTime.Now;
            }

            await _context.SaveChangesAsync();
            return Json(new { success = true, message = "Certidão salva com sucesso!" });
        }

        // POST: /Mei/ExcluirCertidaoMei
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ExcluirCertidaoMei(int id)
        {
            var cert = await _context.MeiCertidoesRegularidade.FindAsync(id);
            if (cert != null)
            {
                _context.MeiCertidoesRegularidade.Remove(cert);
                await _context.SaveChangesAsync();
            }
            return Json(new { success = true, message = "Certidão removida." });
        }

        // GET: /Mei/ConfigurarMei
        public async Task<IActionResult> ConfigurarMei()
        {
            var config = await _meiService.ObterConfiguracaoAsync();
            ViewBag.ContasList = new Microsoft.AspNetCore.Mvc.Rendering.SelectList(
                await _context.Contas.AsNoTracking().OrderByDescending(c => c.Titularidade).ThenBy(c => c.Nome).ToListAsync(),
                "Id", "Nome", config.ContaPjId);
            ViewBag.CategoriasImpostoList = new Microsoft.AspNetCore.Mvc.Rendering.SelectList(
                await _context.Categorias.AsNoTracking().Where(c => !c.ParaTransferencia).OrderBy(c => c.Nome).ToListAsync(),
                "Id", "Nome", config.CategoriaImpostoDasId);

            if (IsAjaxRequest)
                return PartialView(config);

            return View(config);
        }

        // POST: /Mei/ConfigurarMei
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ConfigurarMei(MeiConfiguracao model)
        {
            var config = await _meiService.ObterConfiguracaoAsync();
            config.Cnpj = model.Cnpj;
            config.RazaoSocial = model.RazaoSocial;
            config.NomeFantasia = model.NomeFantasia;
            config.MunicipioUf = model.MunicipioUf;
            config.InscricaoMunicipal = model.InscricaoMunicipal;
            config.TipoAtividade = model.TipoAtividade;
            config.LimiteAnualFaturamento = model.LimiteAnualFaturamento > 0 ? model.LimiteAnualFaturamento : 81000m;
            config.ValorPadraoDas = model.ValorPadraoDas > 0 ? model.ValorPadraoDas : _meiService.ObterValorPadraoDas2026(model.TipoAtividade);
            config.PossuiEmpregado = model.PossuiEmpregado;
            config.DataAberturaCnpj = model.DataAberturaCnpj;
            config.ContaPjId = model.ContaPjId;
            config.CategoriaImpostoDasId = model.CategoriaImpostoDasId;
            config.DataAtualizacao = DateTime.Now;

            await _context.SaveChangesAsync();

            if (IsAjaxRequest)
                return Json(new { success = true, message = "Configurações do MEI atualizadas!" });

            TempData["MensagemSucesso"] = "Configurações do MEI atualizadas!";
            return RedirectToAction(nameof(Index));
        }

        // POST: /Mei/ToggleChecklistMei
        [HttpPost]
        public async Task<IActionResult> ToggleChecklistMei(int id, bool concluido)
        {
            var item = await _context.MeiChecklistItensMensais.FindAsync(id);
            if (item == null) return NotFound();

            item.Concluido = concluido;
            item.DataConclusao = concluido ? DateTime.Now : null;
            await _context.SaveChangesAsync();

            var itensMes = await _context.MeiChecklistItensMensais
                .Where(i => i.Mes == item.Mes && i.Ano == item.Ano)
                .ToListAsync();

            return Json(new
            {
                success = true,
                concluidos = itensMes.Count(i => i.Concluido),
                total = itensMes.Count,
                pendentes = itensMes.Count(i => !i.Concluido)
            });
        }

        // POST: /Mei/AdicionarItemChecklistMei
        [HttpPost]
        public async Task<IActionResult> AdicionarItemChecklistMei(int mes, int ano, string titulo, int? diaVencimento, string? observacao)
        {
            if (string.IsNullOrWhiteSpace(titulo))
                return Json(new { success = false, message = "Informe o título da obrigação/tarefa." });

            var novo = new MeiChecklistItemMensal
            {
                Mes = mes,
                Ano = ano,
                Titulo = titulo.Trim(),
                Descricao = string.IsNullOrWhiteSpace(observacao) ? null : observacao.Trim(),
                Categoria = CategoriaObrigacaoMei.Personalizada,
                DiaReferenciaVencimento = diaVencimento is >= 1 and <= 31 ? diaVencimento : null,
                Personalizado = true,
                Concluido = false
            };

            _context.MeiChecklistItensMensais.Add(novo);
            await _context.SaveChangesAsync();

            return Json(new { success = true, message = "Obrigação adicionada ao checklist e calendário do mês!" });
        }

        // POST: /Mei/ExcluirItemChecklistMei
        [HttpPost]
        public async Task<IActionResult> ExcluirItemChecklistMei(int id)
        {
            var item = await _context.MeiChecklistItensMensais.FindAsync(id);
            if (item == null) return NotFound();
            if (!item.Personalizado)
                return Json(new { success = false, message = "Obrigações legais padrão não podem ser excluídas." });

            _context.MeiChecklistItensMensais.Remove(item);
            await _context.SaveChangesAsync();

            return Json(new { success = true });
        }
    }
}
