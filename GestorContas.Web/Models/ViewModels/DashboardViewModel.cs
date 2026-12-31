
namespace GestorContas.Web.Models.ViewModels
{
    public class DashboardViewModel
    {
        public int MesSelecionado { get; set; }
        public int AnoSelecionado { get; set; }
        public string PeriodoFormatado { get; set; } = string.Empty;
        public List<int> AnosDisponiveis { get; set; } = new();

        public ResumoMensalViewModel ResumoMensal { get; set; } = new();
        public List<ContaSaldoViewModel> Contas { get; set; } = new();
        public GraficoViewModel GraficoFluxoCaixa { get; set; } = new();
        public GraficoViewModel GraficoDespesas { get; set; } = new();
        public GraficoViewModel GraficoEvolucaoSaldo { get; set; } = new();
        public List<CategoriaResumoViewModel> DespesasPorCategoria { get; set; } = new();

        public PatrimonioExecutivoViewModel Patrimonio { get; set; } = new();
        public EficienciaFluxoCaixaViewModel Eficiencia { get; set; } = new();
        public AlocacaoOrcamentariaViewModel Orcamento { get; set; } = new();
        public RiscoConcentracaoViewModel Risco { get; set; } = new();
        public GovernancaPjMeiViewModel GovernancaPj { get; set; } = new();
        public ApuracaoEmprestimosIsoladaViewModel ApuracaoEmprestimos { get; set; } = new();
        public ScoreSaudeFinanceiraViewModel Score { get; set; } = new();
        public DashboardChartsPayloadViewModel ChartsPayload { get; set; } = new();
    }

    public class PatrimonioExecutivoViewModel
    {
        public decimal AtivosLiquidezImediata { get; set; }
        public decimal AtivosRendaFixa { get; set; }
        public decimal AtivosRendaVariavel { get; set; }
        public decimal AtivosTotais { get; set; }
        public decimal PassivosExigibilidades { get; set; }
        public decimal PatrimonioLiquido { get; set; }
        public decimal SaldoCustodiaTerceiros { get; set; }

        public decimal VariacaoPatrimonioMoMPercentual { get; set; }
        public decimal VariacaoPatrimonio6MPercentual { get; set; }
        public decimal IndiceLiquidezPercentual { get; set; }
        public decimal? IndiceSolvencia { get; set; }
    }

    public class EficienciaFluxoCaixaViewModel
    {
        public decimal EntradasOperacionais { get; set; }
        public decimal SaidasOperacionais { get; set; }
        public decimal FluxoCaixaLivre { get; set; }
        public decimal TotalEstornosAbatidosMes { get; set; }
        public decimal SaldoReembolsosTerceirosMes { get; set; }
        public decimal SaldoFluxoEmprestimosMes { get; set; }

        public decimal VariacaoEntradasMoMPercentual { get; set; }
        public decimal VariacaoSaidasMoMPercentual { get; set; }

        public decimal TaxaPoupancaPercentual { get; set; }
        public decimal MetaPoupancaPercentual { get; set; } = 20m;
        public decimal ValorMetaPoupanca { get; set; }
        public decimal DiferencaParaMeta { get; set; }

        public decimal AportesInvestimentoBrutoMes { get; set; }
        public decimal ResgatesInvestimentoMes { get; set; }
        public decimal AportesInvestimentoLiquidoMes { get; set; }
        public decimal TaxaAporteInvestimentoPercentual { get; set; }
        public decimal IndiceCoberturaOperacional { get; set; }

        public decimal ReceitaMedia6Meses { get; set; }
        public decimal BurnRateMedio6Meses { get; set; }
        public decimal BurnRatePjMedio6Meses { get; set; }
        public decimal BurnRateRepassesTerceiros6Meses { get; set; }
        public decimal LiquidezDisponivelReserva { get; set; }
        public decimal RunwayMeses { get; set; }
        public decimal RunwayPatrimonioLiquidoMeses { get; set; }
        public string ClassificacaoRunway { get; set; } = "Em construção";
    }

    public class AlocacaoOrcamentariaViewModel
    {
        public decimal DespesasEssenciais { get; set; }
        public decimal DespesasFlexiveis { get; set; }
        public decimal PesoEssenciaisSobreRendaPercentual { get; set; }
        public decimal PesoFlexiveisSobreRendaPercentual { get; set; }
        public decimal GrauRigidezOrcamentariaPercentual { get; set; }
    }

    public class RiscoConcentracaoViewModel
    {
        public int HhiDespesas { get; set; }
        public string NivelConcentracaoDespesas { get; set; } = "Diversificado";
        public int HhiReceitas6M { get; set; }
        public string NivelConcentracaoReceitas { get; set; } = "Diversificado";

        public int CategoriasPareto80Count { get; set; }
        public int TotalCategoriasComGasto { get; set; }

        public decimal DesvioPadraoReceitas6M { get; set; }
        public decimal CvReceitas6MPercentual { get; set; }
        public decimal DesvioPadraoDespesas6M { get; set; }
        public decimal CvDespesas6MPercentual { get; set; }

        public int AnomaliasDetectadasCount { get; set; }
        public decimal DesbalancoTransferenciasMes { get; set; }
        public decimal DesbalancoBrutoCalendarioMes { get; set; }
        public int ParesConciliadosToleranciaMesCount { get; set; }
        public List<string> TransferenciasViradaMesConciliadas { get; set; } = new();
    }

    public class GovernancaPjMeiViewModel
    {
        public decimal LimiteAnualMei { get; set; } = 81000m;
        public decimal FaturamentoAcumuladoAno { get; set; }
        public decimal PercentualTetoMei { get; set; }
        public decimal ProjecaoAnualRunRate { get; set; }
        public decimal MargemDisponivelTeto { get; set; }

        public decimal RecebiveisAbertosTotal { get; set; }
        public decimal RecebiveisVencidosTotal { get; set; }
        public int RecebiveisVencidosCount { get; set; }
        public decimal RecebiveisProximos30DiasTotal { get; set; }
        public int NotasFiscaisPendentesCount { get; set; }

        public bool DasCompetenciaPago { get; set; }
        public bool DasCompetenciaAVencer { get; set; }
        public int DasPendentesAnoCount { get; set; }
        public int CertidoesAlertaCount { get; set; }
    }

    public class ApuracaoEmprestimosIsoladaViewModel
    {
        public bool PossuiDados { get; set; }
        public decimal TotalTomadoContaControle { get; set; }
        public decimal TotalBaixadoContaControle { get; set; }
        public decimal SaldoContaControle { get; set; }

        public decimal EntradasEmprestimoCaixaProprioAno { get; set; }
        public decimal AmortizacoesPagasCaixaProprioAno { get; set; }
        public decimal AmortizacoesPagasCaixaProprioMes { get; set; }

        public decimal AmortizacoesSemBaixaNaContaControle { get; set; }
        public int AmortizacoesSemBaixaCount { get; set; }
        public decimal SaldoResidualEstimado { get; set; }

        public decimal PatrimonioProprioIsolado { get; set; }
        public decimal PosicaoConsolidadaContabil { get; set; }
        public decimal PosicaoConsolidadaEstimada { get; set; }

        public List<ContaSaldoViewModel> ContasIsoladasEmprestimo { get; set; } = new();
        public List<MovimentoEmprestimoIsoladoViewModel> MovimentosContaControle { get; set; } = new();
        public List<MovimentoEmprestimoIsoladoViewModel> MovimentosCaixaProprio { get; set; } = new();
    }

    public class MovimentoEmprestimoIsoladoViewModel
    {
        public int Id { get; set; }
        public DateTime Data { get; set; }
        public string Descricao { get; set; } = string.Empty;
        public string ContaNome { get; set; } = string.Empty;
        public string CategoriaNome { get; set; } = string.Empty;
        public bool EhEntrada { get; set; }
        public decimal Valor { get; set; }
        public bool SemBaixaPareadaNaContaControle { get; set; }
    }

    public class ScoreSaudeFinanceiraViewModel
    {
        public int NotaGlobal { get; set; }
        public string Rating { get; set; } = "BBB";
        public string DiagnosticoCurto { get; set; } = string.Empty;
        public string CorStatus { get; set; } = "#0D9488";

        public decimal EixoPoupanca { get; set; }
        public decimal EixoLiquidezRunway { get; set; }
        public decimal EixoRigidez503020 { get; set; }
        public decimal EixoEstabilidadeRisco { get; set; }
        public decimal EixoSolvenciaCompliance { get; set; }

        public List<InsightFinanceiroViewModel> Insights { get; set; } = new();
    }

    public class InsightFinanceiroViewModel
    {
        public string Severidade { get; set; } = "info";
        public string Icone { get; set; } = "bi-lightbulb";
        public string Titulo { get; set; } = string.Empty;
        public string Descricao { get; set; } = string.Empty;
        public string? AcaoTexto { get; set; }
        public string? AcaoUrl { get; set; }
    }

    public class DashboardChartsPayloadViewModel
    {
        public List<string> HistoricoLabels { get; set; } = new();
        public List<decimal> HistoricoEntradas { get; set; } = new();
        public List<decimal> HistoricoSaidas { get; set; } = new();
        public List<decimal> HistoricoFluxoLivre { get; set; } = new();
        public List<decimal> HistoricoPatrimonioLiquido { get; set; } = new();
        public List<decimal> HistoricoTaxaPoupanca { get; set; } = new();

        public List<string> ParetoLabels { get; set; } = new();
        public List<decimal> ParetoValores { get; set; } = new();
        public List<decimal> ParetoAcumuladoPercentual { get; set; } = new();
        public List<string> ParetoCores { get; set; } = new();

        public List<string> AlocacaoLabels { get; set; } = new();
        public List<decimal> AlocacaoValores { get; set; } = new();
        public List<string> AlocacaoCores { get; set; } = new();

        public List<string> RadarLabels { get; set; } = new();
        public List<decimal> RadarValores { get; set; } = new();

        public List<string> EvolucaoContasLabels { get; set; } = new();
        public List<DatasetViewModel> EvolucaoContasDatasets { get; set; } = new();
    }
}
