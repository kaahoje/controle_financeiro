using GestorContas.Web.Models.ViewModels;

namespace GestorContas.Web.Services.Dashboard
{
    public interface IDashboardFinanceiroService
    {
        Task<DashboardViewModel> ConstruirDashboardAsync(int mes, int ano);
    }
}
