using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using GestorContas.Web.Models.Enums;

namespace GestorContas.Web.Models
{
    public class Categoria
    {
        [Key]
        public int Id { get; set; }

        [Required(ErrorMessage = "O campo {0} é obrigatório")]
        [StringLength(100, ErrorMessage = "O campo {0} deve ter no máximo {1} caracteres")]
        [Display(Name = "Nome")]
        public string Nome { get; set; }

        [Display(Name = "Papel Contábil no Fluxo")]
        public TipoFluxoCategoria TipoFluxo { get; set; } = TipoFluxoCategoria.DespesaOperacional;

        [Display(Name = "Natureza Orçamentária (50/30/20)")]
        public NaturezaOrcamentariaCategoria NaturezaOrcamentaria { get; set; } = NaturezaOrcamentariaCategoria.Flexivel;

        [Display(Name = "Transferência Interna?")]
        public bool ParaTransferencia { get; set; }

        [Display(Name = "Tributo / Guia DAS MEI?")]
        public bool EhImpostoMei { get; set; } = false;

        [Display(Name = "Classificação Fiscal (IRPF)")]
        public NaturezaFiscalIrpfCategoria NaturezaFiscalIrpf { get; set; } = NaturezaFiscalIrpfCategoria.NaoAplicavel;

        // Navigation property
        public ICollection<Lancamento>? Lancamentos { get; set; }
    }
}
