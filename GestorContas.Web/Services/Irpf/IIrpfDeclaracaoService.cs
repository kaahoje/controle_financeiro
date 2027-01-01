using GestorContas.Web.Models.Enums;
using GestorContas.Web.Models.Patrimonio;
using GestorContas.Web.Models.ViewModels;

namespace GestorContas.Web.Services.Irpf
{
    public interface IIrpfDeclaracaoService
    {
        Task<IrpfDeclaracaoViewModel> ConstruirDeclaracaoAsync(int? anoCalendario);
        Task SalvarConfigAnualAsync(int anoCalendario, int quantidadeDependentes, string? observacoes);
        Task SalvarInformeAsync(IrpfInformeRendimentoAnual informe);
        Task ExcluirInformeAsync(int id);
        Task AlternarComprovanteLancamentoAsync(int lancamentoId);
        Task DefinirComprovanteEmLoteAsync(int anoCalendario, NaturezaFiscalIrpfCategoria natureza, bool confirmado);
    }
}
