
namespace GestorContas.Web.Models.ViewModels
{
    public class CategoriaResumoViewModel
    {
        public int CategoriaId { get; set; }
        public string CategoriaNome { get; set; } = string.Empty;
        public decimal Total { get; set; }

        public int QuantidadeLancamentos { get; set; }
        public decimal PercentualDoTotal { get; set; }
        public decimal PercentualAcumuladoPareto { get; set; }
        public decimal Media6Meses { get; set; }
        public decimal VariacaoVsMediaPercentual { get; set; }
        public decimal ZScore { get; set; }
        public string NaturezaOrcamentaria { get; set; } = "Flexível";
        public bool IsNucleoPareto80 { get; set; }
        public bool IsAnomaliaEstatistica { get; set; }
    }
}
