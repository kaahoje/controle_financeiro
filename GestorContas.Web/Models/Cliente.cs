using System.ComponentModel.DataAnnotations;

namespace GestorContas.Web.Models
{
    public class Cliente
    {
        [Key]
        public int Id { get; set; }

        [Required(ErrorMessage = "O nome do cliente é obrigatório")]
        [StringLength(150)]
        [Display(Name = "Nome")]
        public string Nome { get; set; } = string.Empty;

        [Display(Name = "Ativo")]
        public bool Ativo { get; set; } = true;

        [Display(Name = "Conta no limite do MEI / Empresa?")]
        public bool ContabilizarNoMei { get; set; } = false;

        [Display(Name = "Data de Cadastro")]
        public DateTime DataCadastro { get; set; } = DateTime.Now;

        public ICollection<Prefeitura> Prefeituras { get; set; } = new List<Prefeitura>();
    }
}
