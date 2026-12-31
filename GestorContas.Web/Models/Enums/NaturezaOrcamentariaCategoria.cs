using System.ComponentModel.DataAnnotations;

namespace GestorContas.Web.Models.Enums
{
    public enum NaturezaOrcamentariaCategoria
    {
        [Display(Name = "Essencial (Necessidades - 50%)")]
        Essencial = 1,

        [Display(Name = "Flexível (Estilo de Vida - 30%)")]
        Flexivel = 2
    }
}
