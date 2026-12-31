using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace GestorContas.Web.Models.Mei
{
    public enum TipoAtividadeMei
    {
        [Display(Name = "Prestação de Serviços (ISS)")]
        Servicos = 1,

        [Display(Name = "Comércio ou Indústria (ICMS)")]
        ComercioIndustria = 2,

        [Display(Name = "Comércio e Serviços (ICMS + ISS)")]
        ComercioEServicos = 3,

        [Display(Name = "MEI Caminhoneiro")]
        Caminhoneiro = 4
    }

    public enum StatusRelatorioMei
    {
        [Display(Name = "Rascunho")]
        Rascunho = 0,

        [Display(Name = "Concluído e Assinado")]
        ConcluidoAssinado = 1
    }

    public enum CategoriaObrigacaoMei
    {
        [Display(Name = "Faturamento")]
        Faturamento = 1,

        [Display(Name = "Tributária (DAS)")]
        Tributaria = 2,

        [Display(Name = "Nota Fiscal (NFS-e)")]
        NotaFiscal = 3,

        [Display(Name = "Comunicação Eletrônica (DTE/DET)")]
        ComunicacaoEletronica = 4,

        [Display(Name = "Regularidade e Certidões")]
        RegularidadeCertidoes = 5,

        [Display(Name = "Trabalhista (eSocial/FGTS)")]
        Trabalhista = 6,

        [Display(Name = "Declaração Anual (DASN/IRPF)")]
        DeclaracaoAnual = 7,

        [Display(Name = "Personalizada")]
        Personalizada = 8
    }

    /// <summary>
    /// Dados cadastrais e parâmetros tributários do MEI.
    /// </summary>
    public class MeiConfiguracao
    {
        [Key]
        public int Id { get; set; }

        [Display(Name = "CNPJ")]
        [StringLength(20)]
        public string? Cnpj { get; set; }

        [Display(Name = "Nome Empresarial / Empreendedor Individual")]
        [StringLength(200)]
        public string? RazaoSocial { get; set; }

        [Display(Name = "Nome Fantasia")]
        [StringLength(200)]
        public string? NomeFantasia { get; set; }

        [Display(Name = "Município / UF")]
        [StringLength(120)]
        public string? MunicipioUf { get; set; }

        [Display(Name = "Inscrição Municipal")]
        [StringLength(50)]
        public string? InscricaoMunicipal { get; set; }

        [Display(Name = "Tipo de Atividade MEI")]
        public TipoAtividadeMei TipoAtividade { get; set; } = TipoAtividadeMei.Servicos;

        [Display(Name = "Limite Anual de Faturamento (R$)")]
        [Column(TypeName = "decimal(18,2)")]
        public decimal LimiteAnualFaturamento { get; set; } = 81000m;

        [Display(Name = "Valor Padrão do DAS Mensal (R$)")]
        [Column(TypeName = "decimal(18,2)")]
        public decimal ValorPadraoDas { get; set; } = 86.05m;

        [Display(Name = "Possui Empregado Registrado?")]
        public bool PossuiEmpregado { get; set; } = false;

        [Display(Name = "Data de Abertura do CNPJ")]
        public DateTime? DataAberturaCnpj { get; set; }

        [Display(Name = "Conta Operacional PJ (MEI)")]
        public int? ContaPjId { get; set; }

        [ForeignKey(nameof(ContaPjId))]
        public Conta? ContaPj { get; set; }

        [Display(Name = "Categoria de Impostos / DAS")]
        public int? CategoriaImpostoDasId { get; set; }

        [ForeignKey(nameof(CategoriaImpostoDasId))]
        public Categoria? CategoriaImpostoDas { get; set; }

        public DateTime DataAtualizacao { get; set; } = DateTime.Now;
    }

    /// <summary>
    /// Relatório Mensal das Receitas Brutas (Anexo X da Resolução CGSN nº 140/2018).
    /// </summary>
    public class MeiRelatorioMensal
    {
        [Key]
        public int Id { get; set; }

        [Range(1, 12)]
        public int Mes { get; set; }

        [Range(2000, 2100)]
        public int Ano { get; set; }

        [Display(Name = "I - Revenda de mercadorias com dispensa de documento fiscal")]
        [Column(TypeName = "decimal(18,2)")]
        public decimal ComercioSemNota { get; set; }

        [Display(Name = "II - Revenda de mercadorias com documento fiscal emitido")]
        [Column(TypeName = "decimal(18,2)")]
        public decimal ComercioComNota { get; set; }

        [Display(Name = "IV - Produtos industrializados com dispensa de documento fiscal")]
        [Column(TypeName = "decimal(18,2)")]
        public decimal IndustriaSemNota { get; set; }

        [Display(Name = "V - Produtos industrializados com documento fiscal emitido")]
        [Column(TypeName = "decimal(18,2)")]
        public decimal IndustriaComNota { get; set; }

        [Display(Name = "VII - Prestação de serviços com dispensa de documento fiscal")]
        [Column(TypeName = "decimal(18,2)")]
        public decimal ServicosSemNota { get; set; }

        [Display(Name = "VIII - Prestação de serviços com documento fiscal emitido")]
        [Column(TypeName = "decimal(18,2)")]
        public decimal ServicosComNota { get; set; }

        [Display(Name = "Local de Assinatura")]
        [StringLength(120)]
        public string? LocalAssinatura { get; set; }

        [Display(Name = "Data de Preenchimento / Assinatura")]
        public DateTime? DataPreenchimento { get; set; }

        [Display(Name = "Notas Fiscais de Compras/Despesas Anexadas?")]
        public bool NotasComprasAnexadas { get; set; }

        [Display(Name = "Notas Fiscais de Vendas/Serviços Emitidas Anexadas?")]
        public bool NotasVendasServicosAnexadas { get; set; }

        [Display(Name = "Total de Despesas Comprovadas no Mês (R$)")]
        [Column(TypeName = "decimal(18,2)")]
        public decimal TotalDespesasComprovadasMes { get; set; }

        [Display(Name = "Situação do Relatório")]
        public StatusRelatorioMei Status { get; set; } = StatusRelatorioMei.Rascunho;

        [Display(Name = "Observações")]
        [StringLength(1000)]
        public string? Observacoes { get; set; }

        public int? LancamentoOrigemId { get; set; }

        [ForeignKey(nameof(LancamentoOrigemId))]
        public Lancamento? LancamentoOrigem { get; set; }

        public DateTime DataAtualizacao { get; set; } = DateTime.Now;

        [NotMapped]
        public decimal TotalComercio => ComercioSemNota + ComercioComNota;

        [NotMapped]
        public decimal TotalIndustria => IndustriaSemNota + IndustriaComNota;

        [NotMapped]
        public decimal TotalServicos => ServicosSemNota + ServicosComNota;

        [NotMapped]
        public decimal TotalGeral => TotalComercio + TotalIndustria + TotalServicos;
    }

    /// <summary>
    /// Controle mensal da guia DAS-MEI (PGMEI).
    /// </summary>
    public class MeiDasMensal
    {
        [Key]
        public int Id { get; set; }

        [Range(1, 12)]
        [Display(Name = "Mês de Competência")]
        public int MesCompetencia { get; set; }

        [Range(2000, 2100)]
        [Display(Name = "Ano de Competência")]
        public int AnoCompetencia { get; set; }

        [Display(Name = "Data de Vencimento")]
        public DateTime DataVencimento { get; set; }

        [Display(Name = "INSS (R$)")]
        [Column(TypeName = "decimal(18,2)")]
        public decimal ValorInss { get; set; } = 81.05m;

        [Display(Name = "ICMS (R$)")]
        [Column(TypeName = "decimal(18,2)")]
        public decimal ValorIcms { get; set; } = 0m;

        [Display(Name = "ISS (R$)")]
        [Column(TypeName = "decimal(18,2)")]
        public decimal ValorIss { get; set; } = 5.00m;

        [Display(Name = "Multa / Juros (R$)")]
        [Column(TypeName = "decimal(18,2)")]
        public decimal MultaJuros { get; set; } = 0m;

        [Display(Name = "Valor Total (R$)")]
        [Column(TypeName = "decimal(18,2)")]
        public decimal ValorTotal { get; set; } = 86.05m;

        [Display(Name = "DAS Pago?")]
        public bool Pago { get; set; }

        [Display(Name = "Data do Pagamento")]
        public DateTime? DataPagamento { get; set; }

        [Display(Name = "Nº Documento / Chave PIX / Autenticação")]
        [StringLength(150)]
        public string? CodigoDocumentoOuPix { get; set; }

        [Display(Name = "Observações")]
        [StringLength(1000)]
        public string? Observacoes { get; set; }

        public int? LancamentoOrigemId { get; set; }

        [ForeignKey(nameof(LancamentoOrigemId))]
        public Lancamento? LancamentoOrigem { get; set; }

        public DateTime DataAtualizacao { get; set; } = DateTime.Now;
    }

    /// <summary>
    /// Declaração Anual de Faturamento do Simples Nacional (DASN-SIMEI).
    /// </summary>
    public class MeiDeclaracaoAnual
    {
        [Key]
        public int Id { get; set; }

        [Range(2000, 2100)]
        [Display(Name = "Ano-Calendário")]
        public int AnoCalendario { get; set; }

        [Display(Name = "Receita Bruta Comércio / Indústria (R$)")]
        [Column(TypeName = "decimal(18,2)")]
        public decimal ReceitaComercioIndustria { get; set; }

        [Display(Name = "Receita Bruta Prestação de Serviços (R$)")]
        [Column(TypeName = "decimal(18,2)")]
        public decimal ReceitaServicos { get; set; }

        [Display(Name = "Receita Bruta Total (R$)")]
        [Column(TypeName = "decimal(18,2)")]
        public decimal ReceitaTotal { get; set; }

        [Display(Name = "Despesas Comprovadas no Ano (R$)")]
        [Column(TypeName = "decimal(18,2)")]
        public decimal DespesasComprovadasAno { get; set; }

        [Display(Name = "Possuiu Empregado no Ano-Calendário?")]
        public bool TeveEmpregado { get; set; }

        [Display(Name = "Declaração Retificadora?")]
        public bool Retificadora { get; set; }

        [Display(Name = "Declaração Transmitida?")]
        public bool Transmitida { get; set; }

        [Display(Name = "Data da Transmissão")]
        public DateTime? DataTransmissao { get; set; }

        [Display(Name = "Número do Recibo")]
        [StringLength(100)]
        public string? NumeroRecibo { get; set; }

        [Display(Name = "Valor DAS Excesso de Receita (R$)")]
        [Column(TypeName = "decimal(18,2)")]
        public decimal ValorDasExcesso { get; set; }

        [Display(Name = "Observações")]
        [StringLength(1000)]
        public string? Observacoes { get; set; }

        [Display(Name = "Arquivo do Recibo")]
        [StringLength(300)]
        public string? ArquivoRecibo { get; set; }

        public DateTime DataAtualizacao { get; set; } = DateTime.Now;
    }

    /// <summary>
    /// Certidões negativas e documentos de regularidade fiscal exigidos por prefeituras.
    /// </summary>
    public class MeiCertidaoRegularidade
    {
        [Key]
        public int Id { get; set; }

        [Required(ErrorMessage = "O tipo do documento é obrigatório")]
        [Display(Name = "Certidão / Documento")]
        [StringLength(150)]
        public string TipoDocumento { get; set; } = string.Empty;

        [Display(Name = "Órgão Emissor")]
        [StringLength(120)]
        public string? OrgaoEmissor { get; set; }

        [Display(Name = "Código de Controle / Autenticidade")]
        [StringLength(120)]
        public string? CodigoControle { get; set; }

        [Display(Name = "Data de Emissão")]
        public DateTime? DataEmissao { get; set; }

        [Display(Name = "Data de Validade")]
        public DateTime? DataValidade { get; set; }

        [Display(Name = "Portal de Emissão")]
        [StringLength(300)]
        public string? UrlPortalEmissao { get; set; }

        [Display(Name = "Observações")]
        [StringLength(500)]
        public string? Observacoes { get; set; }

        [Display(Name = "Monitorar Validade")]
        public bool MonitorarValidade { get; set; }

        public DateTime DataAtualizacao { get; set; } = DateTime.Now;
    }

    /// <summary>
    /// Item do checklist mensal de obrigações do MEI.
    /// </summary>
    public class MeiChecklistItemMensal
    {
        [Key]
        public int Id { get; set; }

        [Range(1, 12)]
        public int Mes { get; set; }

        [Range(2000, 2100)]
        public int Ano { get; set; }

        [StringLength(60)]
        public string? CodigoPadrao { get; set; }

        [Required]
        [StringLength(200)]
        public string Titulo { get; set; } = string.Empty;

        [StringLength(500)]
        public string? Descricao { get; set; }

        public CategoriaObrigacaoMei Categoria { get; set; } = CategoriaObrigacaoMei.Personalizada;

        public int? DiaReferenciaVencimento { get; set; }

        public bool Concluido { get; set; }

        public DateTime? DataConclusao { get; set; }

        public bool Personalizado { get; set; }

        [StringLength(500)]
        public string? Observacao { get; set; }
    }
}
