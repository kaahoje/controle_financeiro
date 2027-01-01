using GestorContas.Web.Models.Patrimonio;
using GestorContas.Web.Models.ViewModels;

namespace GestorContas.Web.Services.Balanco
{
    public interface IBalancoPatrimonialService
    {
        Task<BalancoPatrimonialViewModel> ConstruirBalancoAsync(int? ano);
        Task SalvarBemAsync(BemDireitoPatrimonial bem);
        Task ExcluirBemAsync(int id);
        Task SalvarSnapshotContaAsync(int contaId, int ano, decimal saldoEm31Dez, string? observacao);
        Task RemoverSnapshotContaAsync(int contaId, int ano);
    }
}
