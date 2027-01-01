using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using GestorContas.Web.Models.Enums;

namespace GestorContas.Web.Models
{
    public class Lancamento
    {
        [Key]
        public int Id { get; set; }

        [Required(ErrorMessage = "O campo {0} é obrigatório")]
        [StringLength(200, ErrorMessage = "O campo {0} deve ter no máximo {1} caracteres")]
        [Display(Name = "Descrição")]
        public string Descricao { get; set; } = string.Empty;

        [StringLength(200, ErrorMessage = "O campo {0} deve ter no máximo {1} caracteres")]
        [Display(Name = "Descrição no Extrato")]
        public string? DescricaoNoExtrato { get; set; }

        [Required(ErrorMessage = "O campo {0} é obrigatório")]
        [DataType(DataType.Currency)]
        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Valor")]
        public decimal Valor { get; set; }

        [Required(ErrorMessage = "O campo {0} é obrigatório")]
        [Display(Name = "Tipo")]
        public TipoLancamento Tipo { get; set; }

        [Required(ErrorMessage = "O campo {0} é obrigatório")]
        [DataType(DataType.Date)]
        [DisplayFormat(DataFormatString = "{0:dd/MM/yyyy}", ApplyFormatInEditMode = true)]
        [Display(Name = "Data")]
        public DateTime Data { get; set; } = DateTime.Now.Date;

        [Required(ErrorMessage = "O campo {0} é obrigatório")]
        [Display(Name = "Categoria")]
        public int CategoriaId { get; set; }

        // Navigation property
        [Display(Name = "Categoria")]
        public Categoria? Categoria { get; set; }

        [Required(ErrorMessage = "O campo {0} é obrigatório")]
        [Display(Name = "Conta")]
        public int ContaId { get; set; }

        // Navigation property
        [Display(Name = "Conta")]
        public Conta? Conta { get; set; }

        [Display(Name = "Retirada / Remessa de Lucro (PJ → PF)")]
        public bool EhRetiradaLucro { get; set; } = false;

        [Display(Name = "Reembolso / Repasse de Terceiros (Neutro na Renda)")]
        public bool EhReembolsoTerceiros { get; set; } = false;

        [Display(Name = "Comprovante Dedutível IRPF Confirmado")]
        public bool DedutivelIrpfConfirmado { get; set; } = false;

        [StringLength(150)]
        [Display(Name = "Identificador OFX (FITID)")]
        public string? FitIdOfx { get; set; }

        [StringLength(400)]
        [Display(Name = "Assinatura Única OFX")]
        public string? ChaveOfx { get; set; }
    }
}
