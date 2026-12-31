using System.Globalization;
using System.Text.RegularExpressions;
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
            model.TaxaRendimentoMensalReal = ParseDecimalForm(nameof(model.TaxaRendimentoMensalReal), 0.50m, permitirPontoMilhar: false);
            model.FatorCenarioOtimistaRenda = ParseDecimalForm(nameof(model.FatorCenarioOtimistaRenda), 1.15m, permitirPontoMilhar: false);
            model.RendaManualBase = ParseDecimalNullableForm(nameof(model.RendaManualBase), permitirPontoMilhar: true);
            model.DespesaManualBase = ParseDecimalNullableForm(nameof(model.DespesaManualBase), permitirPontoMilhar: true);

            var rendaRef = ParseDecimalNullableForm("RendaCarregadaRef", permitirPontoMilhar: true);
            var despesaRef = ParseDecimalNullableForm("DespesaCarregadaRef", permitirPontoMilhar: true);

            if (model.EstrategiaRenda != EstrategiaProjecaoRenda.Manual &&
                model.RendaManualBase.HasValue && rendaRef.HasValue &&
                Math.Abs(model.RendaManualBase.Value - rendaRef.Value) >= 0.01m)
            {
                model.EstrategiaRenda = EstrategiaProjecaoRenda.Manual;
            }

            if (model.EstrategiaDespesa != EstrategiaProjecaoDespesa.Manual &&
                model.DespesaManualBase.HasValue && despesaRef.HasValue &&
                Math.Abs(model.DespesaManualBase.Value - despesaRef.Value) >= 0.01m)
            {
                model.EstrategiaDespesa = EstrategiaProjecaoDespesa.Manual;
            }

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

            model.ValorAlvo = ParseDecimalForm(nameof(model.ValorAlvo), model.ValorAlvo, permitirPontoMilhar: true);
            model.CapitalInicialAlocado = ParseDecimalForm(nameof(model.CapitalInicialAlocado), model.CapitalInicialAlocado, permitirPontoMilhar: true);
            model.AporteMensalPlanejado = ParseDecimalForm(nameof(model.AporteMensalPlanejado), model.AporteMensalPlanejado, permitirPontoMilhar: true);
            model.ParcelaFinanciamentoPosConquista = ParseDecimalForm(nameof(model.ParcelaFinanciamentoPosConquista), model.ParcelaFinanciamentoPosConquista, permitirPontoMilhar: true);
            model.EconomiaMensalPosConquista = ParseDecimalForm(nameof(model.EconomiaMensalPosConquista), model.EconomiaMensalPosConquista, permitirPontoMilhar: true);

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

        private decimal? ParseDecimalNullableForm(string key, bool permitirPontoMilhar = true)
        {
            if (!Request.Form.TryGetValue(key, out var rawValues))
                return null;

            var raw = rawValues.ToString().Trim();
            if (string.IsNullOrWhiteSpace(raw))
                return null;

            return ParseDecimalString(raw, 0m, permitirPontoMilhar);
        }

        private decimal ParseDecimalForm(string key, decimal padrao = 0m, bool permitirPontoMilhar = false)
        {
            if (!Request.Form.TryGetValue(key, out var rawValues))
                return padrao;

            var raw = rawValues.ToString().Trim();
            if (string.IsNullOrWhiteSpace(raw))
                return padrao;

            return ParseDecimalString(raw, padrao, permitirPontoMilhar);
        }

        private static decimal ParseDecimalString(string raw, decimal padrao, bool permitirPontoMilhar)
        {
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
                if (limpo.LastIndexOf(',') > limpo.LastIndexOf('.'))
                    limpo = limpo.Replace(".", "").Replace(",", ".");
                else
                    limpo = limpo.Replace(",", "");
            }
            else if (temVirgula)
            {
                limpo = limpo.Replace(",", ".");
            }
            else if (temPonto && permitirPontoMilhar && Regex.IsMatch(limpo, @"^-?[1-9]\d{0,2}(\.\d{3})+$"))
            {
                limpo = limpo.Replace(".", "");
            }

            return decimal.TryParse(limpo, NumberStyles.Number, CultureInfo.InvariantCulture, out var val)
                ? val
                : padrao;
        }
    }
}
