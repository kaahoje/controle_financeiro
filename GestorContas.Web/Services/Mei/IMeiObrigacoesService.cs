using GestorContas.Web.Models.Mei;
using GestorContas.Web.Models.ViewModels;

namespace GestorContas.Web.Services.Mei
{
    public interface IMeiObrigacoesService
    {
        DateTime CalcularVencimentoDia20(int ano, int mes);
        decimal ObterValorPadraoDas2026(TipoAtividadeMei tipo);
        (decimal Inss, decimal Icms, decimal Iss) ObterComposicaoDas2026(TipoAtividadeMei tipo);
        decimal CalcularLimiteAnualAplicavel(MeiConfiguracao config, int ano);
        Task<MeiConfiguracao> ObterConfiguracaoAsync();
        Task<PainelMeiPrefeiturasViewModel> ConstruirPainelMeiAsync(int mesFiltro, int anoFiltro);
        Task<RelatorioMeiFormViewModel> ObterFormularioRelatorioAsync(int mes, int ano);
        Task<RelatorioMeiImprimirViewModel> ObterDadosImpressaoRelatorioAsync(int mes, int ano);
        Task<MeiDasMensal> ObterOuCriarDasAsync(int mesCompetencia, int anoCompetencia);
        Task<NotasFiscaisMesViewModel> ObterNotasFiscaisMesAsync(int mes, int ano);
        Task<DeclaracaoAnualMeiFormViewModel> ObterFormularioDeclaracaoAnualAsync(int anoCalendario);
        Task<ResumoAnualMeiViewModel> ObterResumoAnualAsync(int ano);
        Task SincronizarChecklistPorCodigoAsync(int mes, int ano, string codigoPadrao, bool concluido);
        Task SincronizarDasComExtratoPjAsync(int ano);
    }
}
