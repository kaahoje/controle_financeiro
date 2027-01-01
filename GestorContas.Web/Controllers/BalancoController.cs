using System.Globalization;
using System.Text.RegularExpressions;
using GestorContas.Web.Models.Patrimonio;
using GestorContas.Web.Services.Balanco;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GestorContas.Web.Controllers
{
    [Authorize]
    public class BalancoController : Controller
    {
        private readonly IBalancoPatrimonialService _balancoService;

        public BalancoController(IBalancoPatrimonialService balancoService)
        {
            _balancoService = balancoService;
        }

        [HttpGet]
        public async Task<IActionResult> Index(int? ano)
        {
            var vm = await _balancoService.ConstruirBalancoAsync(ano);
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SalvarBem(BemDireitoPatrimonial model, int anoRetorno)
        {
            if (string.IsNullOrWhiteSpace(model.Descricao))
            {
                TempData["Erro"] = "Informe a descrição do bem ou direito.";
                return RedirectToAction(nameof(Index), new { ano = anoRetorno });
            }

            model.ValorCustoIrpf = ParseDecimalForm(nameof(model.ValorCustoIrpf), model.ValorCustoIrpf);
            model.ValorMercadoEstimado = ParseDecimalForm(nameof(model.ValorMercadoEstimado), model.ValorMercadoEstimado);

            await _balancoService.SalvarBemAsync(model);
            TempData["Sucesso"] = $"Bem '{model.Descricao}' salvo no Balanço Patrimonial.";
            return RedirectToAction(nameof(Index), new { ano = anoRetorno });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ExcluirBem(int id, int anoRetorno)
        {
            await _balancoService.ExcluirBemAsync(id);
            TempData["Sucesso"] = "Bem removido do Balanço Patrimonial.";
            return RedirectToAction(nameof(Index), new { ano = anoRetorno });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SalvarSnapshot(int contaId, int ano, string? observacao)
        {
            decimal saldo = ParseDecimalForm("saldoEm31Dez", 0m);
            await _balancoService.SalvarSnapshotContaAsync(contaId, ano, saldo, observacao);
            TempData["Sucesso"] = $"Fechamento manual de 31/12/{ano} salvo para a conta.";
            return RedirectToAction(nameof(Index), new { ano });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> RemoverSnapshot(int contaId, int ano)
        {
            await _balancoService.RemoverSnapshotContaAsync(contaId, ano);
            TempData["Sucesso"] = $"Fechamento manual de 31/12/{ano} removido (voltou ao cálculo automático).";
            return RedirectToAction(nameof(Index), new { ano });
        }

        private decimal ParseDecimalForm(string key, decimal padrao)
        {
            if (!Request.Form.TryGetValue(key, out var rawValues))
                return padrao;

            var raw = rawValues.ToString().Trim();
            if (string.IsNullOrWhiteSpace(raw))
                return padrao;

            var limpo = raw.Replace("R$", "", StringComparison.OrdinalIgnoreCase)
                           .Replace("%", "", StringComparison.OrdinalIgnoreCase)
                           .Replace(" ", "")
                           .Trim();

            if (string.IsNullOrEmpty(limpo))
                return padrao;

            bool temPonto = limpo.Contains('.');
            bool temVirgula = limpo.Contains(',');

            if (temPonto && temVirgula)
            {
                limpo = limpo.LastIndexOf(',') > limpo.LastIndexOf('.')
                    ? limpo.Replace(".", "").Replace(",", ".")
                    : limpo.Replace(",", "");
            }
            else if (temVirgula)
            {
                limpo = limpo.Replace(",", ".");
            }
            else if (temPonto && Regex.IsMatch(limpo, @"^-?[1-9]\d{0,2}(\.\d{3})+$"))
            {
                limpo = limpo.Replace(".", "");
            }

            return decimal.TryParse(limpo, NumberStyles.Number, CultureInfo.InvariantCulture, out var val)
                ? val
                : padrao;
        }
    }
}
