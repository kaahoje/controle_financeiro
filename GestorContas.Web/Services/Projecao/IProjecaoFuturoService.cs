using GestorContas.Web.Models.Projecao;
using GestorContas.Web.Models.ViewModels;

namespace GestorContas.Web.Services.Projecao
{
    public interface IProjecaoFuturoService
    {
        Task<ProjecaoFuturoViewModel> GerarProjecaoCompletaAsync();
        Task SalvarConfiguracaoAsync(ProjecaoConfiguracao configuracao);
        Task<ElementoProjecaoFuturo> SalvarElementoAsync(ElementoProjecaoFuturo elemento);
        Task AlternarAtivoElementoAsync(int id);
        Task ExcluirElementoAsync(int id);
    }
}
