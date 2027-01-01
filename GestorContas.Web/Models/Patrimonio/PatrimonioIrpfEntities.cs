using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using GestorContas.Web.Models.Enums;

namespace GestorContas.Web.Models.Patrimonio
{
    /// <summary>
    /// Bens físicos, imóveis, veículos e outros direitos não representados por saldo em conta bancária.
    /// </summary>
    public class BemDireitoPatrimonial
    {
        [Key]
        public int Id { get; set; }

        [Required]
        [StringLength(160)]
        public string Descricao { get; set; } = string.Empty;

        public GrupoBemIrpf GrupoIrpf { get; set; } = GrupoBemIrpf.OutrosBensDireitos;

        [StringLength(10)]
        public string CodigoIrpf { get; set; } = "01";

        public TitularidadeConta Titularidade { get; set; } = TitularidadeConta.PessoaFisica;

        [StringLength(25)]
        public string? CnpjRelacionado { get; set; }

        [StringLength(1000)]
        public string? DiscriminacaoIrpf { get; set; }

        public int AnoAquisicao { get; set; } = DateTime.Today.Year;

        public int? AnoBaixa { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal ValorCustoIrpf { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal ValorMercadoEstimado { get; set; }

        public DateTime DataAtualizacao { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// Snapshot manual opcional de saldo em 31/12 para anos passados sem extrato completo importado.
    /// </summary>
    public class SaldoFechamentoAnualConta
    {
        [Key]
        public int Id { get; set; }

        public int ContaId { get; set; }

        [ForeignKey(nameof(ContaId))]
        public Conta? Conta { get; set; }

        public int Ano { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal SaldoEm31Dez { get; set; }

        [StringLength(300)]
        public string? Observacao { get; set; }

        public DateTime DataAtualizacao { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// Parâmetros anuais para simulação e organização do IRPF.
    /// </summary>
    public class IrpfConfiguracaoAnual
    {
        [Key]
        public int Id { get; set; }

        public int AnoCalendario { get; set; }

        public int QuantidadeDependentes { get; set; }

        [StringLength(1000)]
        public string? Observacoes { get; set; }

        public DateTime DataAtualizacao { get; set; } = DateTime.UtcNow;
    }

    /// <summary>
    /// Informes de rendimentos anuais de fontes pagadoras (salários, pró-labore, etc.).
    /// </summary>
    public class IrpfInformeRendimentoAnual
    {
        [Key]
        public int Id { get; set; }

        public int AnoCalendario { get; set; }

        [Required]
        [StringLength(160)]
        public string NomeFontePagadora { get; set; } = string.Empty;

        [StringLength(25)]
        public string? CnpjFontePagadora { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal RendimentosTributaveisBrutos { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal PrevidenciaOficial { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal IrrfRetido { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal DecimoTerceiroLiquido { get; set; }

        [Column(TypeName = "decimal(18,2)")]
        public decimal RendimentosIsentos { get; set; }

        public DateTime DataAtualizacao { get; set; } = DateTime.UtcNow;
    }
}
