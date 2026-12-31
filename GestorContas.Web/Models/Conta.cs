using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using GestorContas.Web.Models.Enums;

namespace GestorContas.Web.Models
{
    public class Conta
    {
        [Key]
        public int Id { get; set; }

        [Required(ErrorMessage = "O campo {0} é obrigatório")]
        [StringLength(100, ErrorMessage = "O campo {0} deve ter no máximo {1} caracteres")]
        [Display(Name = "Nome")]
        public string Nome { get; set; }

        [StringLength(500, ErrorMessage = "O campo {0} deve ter no máximo {1} caracteres")]
        [Display(Name = "Descrição")]
        public string? Descricao { get; set; }

        [DataType(DataType.Currency)]
        [Column(TypeName = "decimal(18,2)")]
        [Display(Name = "Saldo Inicial")]
        public decimal SaldoInicial { get; set; } = 0;

        [Display(Name = "Classe Patrimonial")]
        public ClassePatrimonialConta ClassePatrimonial { get; set; } = ClassePatrimonialConta.LiquidezOperacional;

        [Display(Name = "Titularidade")]
        public TitularidadeConta Titularidade { get; set; } = TitularidadeConta.PessoaFisica;

        [Display(Name = "Ativa")]
        public bool Ativa { get; set; } = true;

        [Display(Name = "Considerar no diagnóstico")]
        public bool ConsiderarNoDiagnostico { get; set; } = true;

        [Range(0, 15, ErrorMessage = "O campo {0} deve estar entre {1} e {2} dias")]
        [Display(Name = "Prazo para registro no extrato (dias)")]
        public int DiasToleranciaExtrato { get; set; } = 0;

        // Navigation property
        public ICollection<Lancamento>? Lancamentos { get; set; }
    }
}
