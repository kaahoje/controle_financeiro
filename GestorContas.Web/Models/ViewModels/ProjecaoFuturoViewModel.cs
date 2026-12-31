using GestorContas.Web.Models.Projecao;

namespace GestorContas.Web.Models.ViewModels
{
    public class ProjecaoFuturoViewModel
    {
        public ProjecaoConfiguracao Configuracao { get; set; } = new();
        public List<ElementoProjecaoFuturo> Elementos { get; set; } = new();
        public List<DiagnosticoElementoProjecaoViewModel> DiagnosticosObjetivos { get; set; } = new();

        // Posição Atual (Marco Zero)
        public DateTime DataReferencia { get; set; } = DateTime.Today;
        public decimal PatrimonioLiquidoAtual { get; set; }
        public decimal ReservaLiquidezAtual { get; set; }
        public decimal PassivosCreditoAtual { get; set; }
        public decimal PassivosIsoladosAtual { get; set; }

        // Estatísticas Históricas de Renda Variável & Despesas
        public List<MesHistoricoProjecaoDto> HistoricoMensal { get; set; } = new();
        public List<EstimadorRendaDto> EstimadoresRenda { get; set; } = new();
        public decimal RendaMedianaAparada6M { get; set; }
        public decimal RendaPisoSeguro6M { get; set; }
        public decimal RendaWma6M { get; set; }
        public decimal RendaMedia12M { get; set; }
        public decimal DesvioPadraoRenda6M { get; set; }
        public decimal CoeficienteVariacaoRenda6M { get; set; }
        public decimal MenorRenda6M { get; set; }
        public decimal MaiorRenda6M { get; set; }

        public decimal DespesaMedia6M { get; set; }
        public decimal DespesaMedia12M { get; set; }
        public decimal DespesaPercentil75_6M { get; set; }
        public decimal DespesaEssencialMedia6M { get; set; }
        public decimal DespesaFlexivelMedia6M { get; set; }
        public decimal ReservaIdealRecomendada { get; set; }

        // Parâmetros Aplicados nos 3 Cenários
        public decimal RendaBaseAplicada { get; set; }
        public decimal RendaConservadoraAplicada { get; set; }
        public decimal RendaOtimistaAplicada { get; set; }
        public decimal DespesaBaseAplicada { get; set; }
        public decimal DespesaConservadoraAplicada { get; set; }
        public decimal DespesaOtimistaAplicada { get; set; }

        public decimal CapacidadePoupancaMensalBase => RendaBaseAplicada - DespesaBaseAplicada;
        public decimal CapacidadePoupancaMensalConservadora => RendaConservadoraAplicada - DespesaConservadoraAplicada;
        public decimal CapacidadePoupancaMensalOtimista => RendaOtimistaAplicada - DespesaOtimistaAplicada;

        public decimal TotalAportesObjetivosAtivos { get; set; }
        public decimal FolgaMensalPosObjetivosBase => CapacidadePoupancaMensalBase - TotalAportesObjetivosAtivos;
        public decimal FolgaMensalPosObjetivosConservadora => CapacidadePoupancaMensalConservadora - TotalAportesObjetivosAtivos;

        // Resumo no Fim do Horizonte
        public decimal PatrimonioFinalBase { get; set; }
        public decimal PatrimonioFinalConservador { get; set; }
        public decimal PatrimonioFinalOtimista { get; set; }
        public int MesesAutonomiaAtual => DespesaBaseAplicada > 0 ? (int)Math.Floor(ReservaLiquidezAtual / DespesaBaseAplicada) : 0;

        // Simulação Baseada no Último Mês Realizado
        public string UltimoMesCompetenciaLabel { get; set; } = string.Empty;
        public decimal RendaUltimoMes { get; set; }
        public decimal DespesaUltimoMes { get; set; }
        public decimal SaldoLivreUltimoMes => RendaUltimoMes - DespesaUltimoMes;
        public decimal PatrimonioFinalUltimoMes { get; set; }

        // Séries para Chart.js e Tabela Anual
        public List<PontoProjecaoMensalDto> SerieMensal { get; set; } = new();
        public List<ResumoAnualProjecaoDto> ResumoAnual { get; set; } = new();
    }

    public class MesHistoricoProjecaoDto
    {
        public string Competencia { get; set; } = string.Empty;
        public string Label { get; set; } = string.Empty;
        public decimal RendaLimpa { get; set; }
        public decimal DespesaLimpa { get; set; }
        public decimal SaldoLivre => RendaLimpa - DespesaLimpa;
    }

    public class EstimadorRendaDto
    {
        public EstrategiaProjecaoRenda Estrategia { get; set; }
        public string Nome { get; set; } = string.Empty;
        public string Subtitulo { get; set; } = string.Empty;
        public decimal Valor { get; set; }
        public decimal? DespesaAssociada { get; set; }
        public bool Selecionado { get; set; }
        public bool Recomendado { get; set; }
    }

    public class DiagnosticoElementoProjecaoViewModel
    {
        public ElementoProjecaoFuturo Elemento { get; set; } = new();
        public decimal SaldoRestanteMeta { get; set; }
        public decimal AporteNecessarioNoPrazo { get; set; }
        public int? MesConquistaEstimadoBase { get; set; }
        public int? MesConquistaEstimadoConservador { get; set; }
        public DateTime? DataEstimadaBase { get; set; }
        public DateTime? DataEstimadaConservadora { get; set; }
        public decimal ImpactoLiquidoPosConquista { get; set; }
        public decimal ComprometimentoRendaConservadoraPct { get; set; }
        public StatusViabilidadeObjetivo Status { get; set; }
        public string MensagemDiagnostico { get; set; } = string.Empty;
    }

    public class PontoProjecaoMensalDto
    {
        public int MesIndice { get; set; }
        public string Label { get; set; } = string.Empty;
        public decimal PatrimonioBase { get; set; }
        public decimal PatrimonioConservador { get; set; }
        public decimal PatrimonioOtimista { get; set; }
        public decimal PatrimonioUltimoMes { get; set; }
        public decimal FluxoLivreBase { get; set; }
        public decimal FluxoLivreConservador { get; set; }
        public decimal FluxoLivreOtimista { get; set; }
        public decimal FluxoLivreUltimoMes { get; set; }
        public string? MarcosNoMes { get; set; }
    }

    public class ResumoAnualProjecaoDto
    {
        public int AnoNumero { get; set; }
        public int AnoCalendario { get; set; }
        public decimal RendaAcumuladaBase { get; set; }
        public decimal DespesaAcumuladaBase { get; set; }
        public decimal FluxoLivreAnualBase { get; set; }
        public decimal PatrimonioFimAnoBase { get; set; }
        public decimal PatrimonioFimAnoConservador { get; set; }
        public decimal PatrimonioFimAnoOtimista { get; set; }
        public decimal PatrimonioFimAnoUltimoMes { get; set; }
        public List<string> ConquistasNoAno { get; set; } = new();
    }
}
