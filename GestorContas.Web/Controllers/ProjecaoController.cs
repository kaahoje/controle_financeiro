using GestorContas.Web.Models.Projecao;
using GestorContas.Web.Services.Projecao;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GestorContas.Web.Controllers
{
    [Authorize]
    public class ProjecaoController : Controller
    {
        private readonly IProjecaoFuturoService _projecaoService;

        public ProjecaoController(IProjecaoFuturoService projecaoService)
        {
            _projecaoService = projecaoService;
        }

        [HttpGet]
        public async Task<IActionResult> Index()
        {
            var vm = await _projecaoService.GerarProjecaoCompletaAsync();
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SalvarConfiguracao(ProjecaoConfiguracao model)
        {
            await _projecaoService.SalvarConfiguracaoAsync(model);
            TempData["Sucesso"] = "Parâmetros de renda variável e horizonte atualizados.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SalvarElemento(ElementoProjecaoFuturo model)
        {
            if (string.IsNullOrWhiteSpace(model.Titulo))
            {
                TempData["Erro"] = "Informe o título do objetivo ou evento futuro.";
                return RedirectToAction(nameof(Index));
            }

            await _projecaoService.SalvarElementoAsync(model);
            TempData["Sucesso"] = model.Id == 0
                ? $"Elemento '{model.Titulo}' adicionado à projeção."
                : $"Elemento '{model.Titulo}' atualizado.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AlternarElemento(int id)
        {
            await _projecaoService.AlternarAtivoElementoAsync(id);
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ExcluirElemento(int id)
        {
            await _projecaoService.ExcluirElementoAsync(id);
            TempData["Sucesso"] = "Elemento removido da projeção.";
            return RedirectToAction(nameof(Index));
        }
    }
}
