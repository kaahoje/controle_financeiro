using System.ComponentModel.DataAnnotations;

namespace GestorContas.Web.Models.Enums
{
    public enum TipoFluxoCategoria
    {
        [Display(Name = "Despesa / Gasto Operacional")]
        DespesaOperacional = 1,

        [Display(Name = "Receita / Renda Própria")]
        ReceitaOperacional = 2,

        [Display(Name = "Reembolso / Repasse de Terceiros (Neutro)")]
        ReembolsoOuRepasseTerceiros = 3,

        [Display(Name = "Empréstimo / Amortização (Apuração Isolada)")]
        EmprestimoOuAmortizacao = 4
    }
}
