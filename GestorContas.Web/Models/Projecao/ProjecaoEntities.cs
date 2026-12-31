using System.ComponentModel.DataAnnotations;

namespace GestorContas.Web.Models.Projecao
{
    public enum EstrategiaProjecaoRenda
    {
        [Display(Name = "Média Aparada 6M (Anti-Outlier)")]
        MedianaAparada6Meses = 1,

        [Display(Name = "Piso Seguro (Média - 0,5σ)")]
        ConservadoraDescontoVolatilidade = 2,

        [Display(Name = "Média Ponderada 6M (Tendência Recente)")]
        MediaPonderadaRecente6Meses = 3,

        [Display(Name = "Média Ciclo 12M (Sazonalidade)")]
        MediaCiclo12Meses = 4,

        [Display(Name = "Valor Manual Definido")]
        Manual = 5,

        [Display(Name = "Último Mês Realizado")]
        UltimoMesRealizado = 6
    }

    public enum EstrategiaProjecaoDespesa
    {
        [Display(Name = "Média Móvel 6M")]
        Media6Meses = 1,

        [Display(Name = "Média Ciclo 12M")]
        Media12Meses = 2,

        [Display(Name = "Percentil 75 (6M - Conservador)")]
        Percentil75_6Meses = 3,

        [Display(Name = "Valor Manual Definido")]
        Manual = 4,

        [Display(Name = "Último Mês Realizado")]
        UltimoMesRealizado = 5
    }

    public enum TipoElementoFuturo
    {
        [Display(Name = "Objetivo / Aquisição")]
        ObjetivoAquisicao = 1,

        [Display(Name = "Receita Recorrente Futura")]
        ReceitaRecorrenteFutura = 2,

        [Display(Name = "Despesa Recorrente Futura")]
        DespesaRecorrenteFutura = 3,

        [Display(Name = "Entrada Pontual (Ex: Bônus / Venda)")]
        EventoPontualEntrada = 4,

        [Display(Name = "Saída Pontual (Ex: Reforma / Viagem)")]
        EventoPontualSaida = 5
    }

    public enum CategoriaObjetivoFuturo
    {
        [Display(Name = "Casa Própria / Imóvel")]
        ImovelCasaPropria = 1,

        [Display(Name = "Reserva de Emergência")]
        ReservaEmergencia = 2,

        [Display(Name = "Veículo")]
        Veiculo = 3,

        [Display(Name = "Quitação de Dívida")]
        QuitacaoDivida = 4,

        [Display(Name = "Educação / Viagem")]
        EducacaoViagem = 5,

        [Display(Name = "Independência Financeira")]
        IndependenciaFinanceira = 6,

        [Display(Name = "Outros")]
        Outros = 99
    }

    public enum PrioridadeObjetivoFuturo
    {
        [Display(Name = "Essencial")]
        Essencial = 1,

        [Display(Name = "Alta")]
        Alta = 2,

        [Display(Name = "Média")]
        Media = 3,

        [Display(Name = "Desejável")]
        Desejavel = 4
    }

    public enum StatusViabilidadeObjetivo
    {
        [Display(Name = "Viável no Prazo")]
        ViavelNoPrazo = 1,

        [Display(Name = "Viável com Ajuste de Prazo")]
        ViavelComAjustePrazo = 2,

        [Display(Name = "Atenção na Capacidade Conservadora")]
        RiscoCapacidadeConservadora = 3,

        [Display(Name = "Requer Replanejamento")]
        InviavelNoCenarioAtual = 4
    }

    public class ProjecaoConfiguracao
    {
        public int Id { get; set; }

        [Range(6, 360)]
        public int HorizonteMeses { get; set; } = 60;

        public EstrategiaProjecaoRenda EstrategiaRenda { get; set; } = EstrategiaProjecaoRenda.MedianaAparada6Meses;

        public decimal? RendaManualBase { get; set; }

        public EstrategiaProjecaoDespesa EstrategiaDespesa { get; set; } = EstrategiaProjecaoDespesa.Media6Meses;

        public decimal? DespesaManualBase { get; set; }

        /// <summary>
        /// Taxa real de rendimento mensal sobre o capital acumulado (% ao mês). Ex: 0.50 = 0,50% a.m.
        /// </summary>
        public decimal TaxaRendimentoMensalReal { get; set; } = 0.50m;

        public int ReservaMinimaSegurancaMeses { get; set; } = 6;

        public decimal FatorCenarioOtimistaRenda { get; set; } = 1.15m;

        public bool IncluirPassivosIsoladosNaMeta { get; set; } = false;

        public DateTime DataAtualizacao { get; set; } = DateTime.UtcNow;
    }

    public class ElementoProjecaoFuturo
    {
        public int Id { get; set; }

        [Required]
        [MaxLength(120)]
        public string Titulo { get; set; } = string.Empty;

        [MaxLength(500)]
        public string? Descricao { get; set; }

        public TipoElementoFuturo Tipo { get; set; } = TipoElementoFuturo.ObjetivoAquisicao;

        public CategoriaObjetivoFuturo CategoriaObjetivo { get; set; } = CategoriaObjetivoFuturo.ImovelCasaPropria;

        public PrioridadeObjetivoFuturo Prioridade { get; set; } = PrioridadeObjetivoFuturo.Alta;

        public bool AtivoNoCenario { get; set; } = true;

        /// <summary>
        /// Para Objetivo: valor alvo (ex: entrada da casa ou valor total).
        /// Para Recorrência/Evento: valor mensal ou pontual.
        /// </summary>
        public decimal ValorAlvo { get; set; }

        /// <summary>
        /// Parcela do patrimônio atual já reservada para este objetivo.
        /// </summary>
        public decimal CapitalInicialAlocado { get; set; }

        /// <summary>
        /// Aporte mensal dedicado ao objetivo (ou valor mensal para recorrências).
        /// </summary>
        public decimal AporteMensalPlanejado { get; set; }

        /// <summary>
        /// Meses até a conquista (Objetivo), duração em meses (Recorrência, 0 = todo horizonte) ou mês de ocorrência (Pontual).
        /// </summary>
        public int PrazoMeses { get; set; } = 24;

        /// <summary>
        /// Mês relativo de início (1 = próximo mês).
        /// </summary>
        public int MesInicio { get; set; } = 1;

        /// <summary>
        /// Parcela mensal pós-conquista (ex: prestação do financiamento imobiliário após pagar a entrada).
        /// </summary>
        public decimal ParcelaFinanciamentoPosConquista { get; set; }

        /// <summary>
        /// Duração do financiamento pós-conquista em meses.
        /// </summary>
        public int PrazoFinanciamentoMeses { get; set; }

        /// <summary>
        /// Economia mensal gerada após a conquista (ex: aluguel evitado ao comprar casa própria).
        /// </summary>
        public decimal EconomiaMensalPosConquista { get; set; }

        public DateTime DataCriacao { get; set; } = DateTime.UtcNow;

        public DateTime DataAtualizacao { get; set; } = DateTime.UtcNow;
    }
}
