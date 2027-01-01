using System.Globalization;
using System.Text.RegularExpressions;
using GestorContas.Web.Models.Enums;
using GestorContas.Web.Models.Patrimonio;
using GestorContas.Web.Services.Irpf;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace GestorContas.Web.Controllers
{
    [Authorize]
    public class IrpfController : Controller
    {
        private readonly IIrpfDeclaracaoService _irpfService;

        public IrpfController(IIrpfDeclaracaoService irpfService)
        {
            _irpfService = irpfService;
        }

        [HttpGet]
        public async Task<IActionResult> Index(int? ano)
        {
            var vm = await _irpfService.ConstruirDeclaracaoAsync(ano);
            return View(vm);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SalvarConfigAnual(int anoCalendario, int quantidadeDependentes, string? observacoes)
        {
            await _irpfService.SalvarConfigAnualAsync(anoCalendario, quantidadeDependentes, observacoes);
            TempData["Sucesso"] = $"Parâmetros do IRPF {anoCalendario} atualizados.";
            return RedirectToAction(nameof(Index), new { ano = anoCalendario });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SalvarInforme(IrpfInformeRendimentoAnual model)
        {
            if (string.IsNullOrWhiteSpace(model.NomeFontePagadora))
            {
                TempData["Erro"] = "Informe o nome da fonte pagadora.";
                return RedirectToAction(nameof(Index), new { ano = model.AnoCalendario });
            }

            model.RendimentosTributaveisBrutos = ParseDecimalForm(nameof(model.RendimentosTributaveisBrutos), model.RendimentosTributaveisBrutos);
            model.PrevidenciaOficial = ParseDecimalForm(nameof(model.PrevidenciaOficial), model.PrevidenciaOficial);
            model.IrrfRetido = ParseDecimalForm(nameof(model.IrrfRetido), model.IrrfRetido);
            model.DecimoTerceiroLiquido = ParseDecimalForm(nameof(model.DecimoTerceiroLiquido), model.DecimoTerceiroLiquido);
            model.RendimentosIsentos = ParseDecimalForm(nameof(model.RendimentosIsentos), model.RendimentosIsentos);

            await _irpfService.SalvarInformeAsync(model);
            TempData["Sucesso"] = $"Informe '{model.NomeFontePagadora}' salvo para {model.AnoCalendario}.";
            return RedirectToAction(nameof(Index), new { ano = model.AnoCalendario });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> ExcluirInforme(int id, int anoCalendario)
        {
            await _irpfService.ExcluirInformeAsync(id);
            TempData["Sucesso"] = "Informe de rendimentos removido.";
            return RedirectToAction(nameof(Index), new { ano = anoCalendario });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> AlternarComprovante(int lancamentoId, int anoCalendario)
        {
            await _irpfService.AlternarComprovanteLancamentoAsync(lancamentoId);
            return RedirectToAction(nameof(Index), new { ano = anoCalendario });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DefinirComprovanteEmLote(int anoCalendario, NaturezaFiscalIrpfCategoria natureza, bool confirmado)
        {
            await _irpfService.DefinirComprovanteEmLoteAsync(anoCalendario, natureza, confirmado);
            TempData["Sucesso"] = "Comprovantes atualizados em lote.";
            return RedirectToAction(nameof(Index), new { ano = anoCalendario });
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
