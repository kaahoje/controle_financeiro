namespace GestorContas.Web.Models.ViewModels
{
    public class ItemEmpacotadorNotaDto
    {
        public int Id { get; set; }
        public string ClienteNome { get; set; } = "-";
        public string Descricao { get; set; } = string.Empty;
        public decimal Valor { get; set; }
        public DateTime? DataVencimento { get; set; }
        public DateTime? DataRecebimento { get; set; }
        public string? NumeroNotaFiscal { get; set; }
        public string? ArquivoNotaFiscal { get; set; }
        public bool ArquivoExisteFisicamente { get; set; }
        public string? MotivoAlerta { get; set; }
    }
}
