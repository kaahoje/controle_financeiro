using System.ComponentModel.DataAnnotations;

namespace GestorContas.Web.Models
{
    public class Seguranca2Fa
    {
        [Key]
        public int Id { get; set; }

        [Required]
        public string TotpSecretProtegido { get; set; } = string.Empty;

        [Required]
        public string SenhaMestraHash { get; set; } = string.Empty;

        [Required]
        [StringLength(120)]
        public string AlgoritmoCriptografia { get; set; } = string.Empty;

        public bool Ativo { get; set; } = true;

        public DateTime DataConfiguracao { get; set; } = DateTime.Now;

        public DateTime? UltimoAcesso { get; set; }
    }
}
