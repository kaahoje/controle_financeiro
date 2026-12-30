using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace GestorContas.Web.Models
{
    public class Prefeitura
    {
        [Key]
        public int Id { get; set; }

        [Required(ErrorMessage = "A descrição é obrigatória")]
        [Display(Name = "Descrição")]
        public string? Descricao { get; set; }

        public DateTime? Data { get; set; }

        [Required(ErrorMessage = "O valor é obrigatório")]
        [Range(0.01, double.MaxValue, ErrorMessage = "O valor deve ser maior que zero")]
        public decimal? Valor { get; set; }

        [Display(Name = "É Recebimento?")]
        public bool Entrada { get; set; }

        [Required(ErrorMessage = "A data de vencimento é obrigatória")]
        [Display(Name = "Vencimento da Parcela")]
        public DateTime? VencimentoDaParcela { get; set; }

        [Display(Name = "Compõe Faturamento MEI?")]
        public bool ConsiderarNoFaturamentoMei { get; set; } = true;

        [Display(Name = "NFS-e Emitida?")]
        public bool NotaFiscalEmitida { get; set; } = false;

        [Display(Name = "Nº da NFS-e")]
        public string? NumeroNotaFiscal { get; set; }

        [Display(Name = "Data Emissão NFS-e")]
        public DateTime? DataEmissaoNota { get; set; }

        [Display(Name = "Arquivo da NFS-e")]
        public string? ArquivoNotaFiscal { get; set; }

        [Display(Name = "Liquidado / Recebido?")]
        public bool RecebidoEfetivamente { get; set; } = false;

        [Display(Name = "Data do Recebimento")]
        public DateTime? DataRecebimentoEfetivo { get; set; }

        [Display(Name = "Cliente")]
        public int? ClienteId { get; set; }

        [ForeignKey(nameof(ClienteId))]
        public Cliente? Cliente { get; set; }
    }
}
