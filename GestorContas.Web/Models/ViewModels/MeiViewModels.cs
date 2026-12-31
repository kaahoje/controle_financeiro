using GestorContas.Web.Models.Mei;

namespace GestorContas.Web.Models.ViewModels
{
    public enum NivelAlertaTetoMei
    {
        Normal = 0,
        Atencao80 = 1,
        ExcessoAte20 = 2,
        DesenquadramentoRetroativo = 3
    }

    public class PainelMeiPrefeiturasViewModel
    {
        public int MesCalendario { get; set; }
        public int AnoCalendario { get; set; }
        public string NomeMesCalendario { get; set; } = string.Empty;
        public bool FiltroMesEraTodos { get; set; }
        public bool FiltroAnoEraTodos { get; set; }

        public MeiConfiguracao Configuracao { get; set; } = new();

        // Teto anual
        public int AnoReferenciaTeto { get; set; }
        public decimal LimiteAnualAplicavel { get; set; }
        public decimal FaturamentoPrefeiturasAno { get; set; }
        public decimal FaturamentoRelatoriosAno { get; set; }
        public decimal FaturamentoConsideradoTeto { get; set; }
        public decimal PercentualUsoTeto { get; set; }
        public decimal SaldoRestanteTeto { get; set; }
        public NivelAlertaTetoMei NivelAlertaTeto { get; set; }

        // Status do mês selecionado
        public MeiRelatorioMensal? RelatorioMesAtual { get; set; }
        public MeiRelatorioMensal? RelatorioCompetenciaAnterior { get; set; }
        public MeiDasMensal? DasVencendoNoMes { get; set; }
        public int MesCompetenciaDasNoMes { get; set; }
        public int AnoCompetenciaDasNoMes { get; set; }
        public DateTime DataVencimentoDasNoMes { get; set; }

        public decimal TotalPrefeiturasMeiMes { get; set; }
        public int QtdPrefeiturasMeiMes { get; set; }
        public int QtdNotasEmitidasMes { get; set; }
        public int QtdRecebidosEfetivosMes { get; set; }

        public int CertidoesVencidasCount { get; set; }
        public int CertidoesVencendoCount { get; set; }

        public bool DeclaracaoAnualPendente { get; set; }
        public int AnoDeclaracaoPendente { get; set; }

        // Checklist mensal
        public List<ItemChecklistMeiDto> ItensChecklist { get; set; } = new();
        public int TotalChecklist => ItensChecklist.Count;
        public int ConcluidosChecklist => ItensChecklist.Count(i => i.Concluido);
        public int PendentesChecklist => ItensChecklist.Count(i => !i.Concluido);
        public int AtrasadosChecklist => ItensChecklist.Count(i => i.Atrasado);
        public decimal PercentualChecklist => TotalChecklist == 0 ? 0m : Math.Round((decimal)ConcluidosChecklist * 100m / TotalChecklist, 0);

        // Calendário mensal (semanas x 7 dias Dom..Sáb)
        public List<List<DiaCalendarioMeiDto>> SemanasCalendario { get; set; } = new();
    }

    public class ItemChecklistMeiDto
    {
        public int Id { get; set; }
        public int Mes { get; set; }
        public int Ano { get; set; }
        public string? CodigoPadrao { get; set; }
        public string Titulo { get; set; } = string.Empty;
        public string? Descricao { get; set; }
        public CategoriaObrigacaoMei Categoria { get; set; }
        public int? DiaReferenciaVencimento { get; set; }
        public DateTime? DataLimiteCalculada { get; set; }
        public bool Concluido { get; set; }
        public DateTime? DataConclusao { get; set; }
        public bool Personalizado { get; set; }
        public string? Observacao { get; set; }
        public bool SincronizadoAutomaticamente { get; set; }
        public string? TextoStatusAutomatico { get; set; }
        public string? AcaoModalUrl { get; set; }
        public string? AcaoModalTitulo { get; set; }
        public string? AcaoModalTamanho { get; set; }
        public string? LinkExterno { get; set; }

        public bool Atrasado => !Concluido && DataLimiteCalculada.HasValue && DataLimiteCalculada.Value.Date < DateTime.Today;
    }

    public class DiaCalendarioMeiDto
    {
        public DateTime Data { get; set; }
        public bool PertenceAoMes { get; set; }
        public bool EhHoje { get; set; }
        public bool EhFimDeSemana { get; set; }
        public List<EventoCalendarioMeiDto> Eventos { get; set; } = new();
    }

    public class EventoCalendarioMeiDto
    {
        public string Tipo { get; set; } = string.Empty; // Recebimento, Pagamento, ObrigacaoMei, Certidao, Personalizado
        public string Titulo { get; set; } = string.Empty;
        public string? Subtitulo { get; set; }
        public string CorBadge { get; set; } = "primary"; // success, danger, warning, primary, info, secondary
        public string Icone { get; set; } = "bi-calendar-event";
        public bool Concluido { get; set; }
        public string? AcaoModalUrl { get; set; }
        public string? AcaoModalTitulo { get; set; }
        public string? AcaoModalTamanho { get; set; }
    }

    public class RelatorioMeiFormViewModel
    {
        public MeiRelatorioMensal Relatorio { get; set; } = new();
        public MeiConfiguracao Configuracao { get; set; } = new();
        public string NomeMes { get; set; } = string.Empty;
        public decimal TotalPrefeiturasComNota { get; set; }
        public decimal TotalPrefeiturasSemNota { get; set; }
        public decimal TotalPrefeiturasMei { get; set; }
        public decimal TotalPagamentosPrefeiturasMes { get; set; }
        public int QtdRecebimentosMei { get; set; }
        public int QtdNotasEmitidas { get; set; }
        public List<Prefeitura> RecebimentosDoMes { get; set; } = new();
        public List<Lancamento> DespesasPjDoMes { get; set; } = new();
    }

    public class RelatorioMeiImprimirViewModel
    {
        public MeiRelatorioMensal Relatorio { get; set; } = new();
        public MeiConfiguracao Configuracao { get; set; } = new();
        public string NomeMes { get; set; } = string.Empty;
        public List<Prefeitura> RecebimentosDoMes { get; set; } = new();
    }

    public class NotasFiscaisMesViewModel
    {
        public int Mes { get; set; }
        public int Ano { get; set; }
        public string NomeMes { get; set; } = string.Empty;
        public List<ItemNotaFiscalPrefeituraInput> Itens { get; set; } = new();
    }

    public class ItemNotaFiscalPrefeituraInput
    {
        public int Id { get; set; }
        public string? Descricao { get; set; }
        public decimal Valor { get; set; }
        public DateTime? VencimentoDaParcela { get; set; }
        public bool ConsiderarNoFaturamentoMei { get; set; }
        public bool NotaFiscalEmitida { get; set; }
        public string? NumeroNotaFiscal { get; set; }
        public DateTime? DataEmissaoNota { get; set; }
        public bool RecebidoEfetivamente { get; set; }
        public DateTime? DataRecebimentoEfetivo { get; set; }
        public string? ArquivoNotaFiscal { get; set; }
    }

    public class DeclaracaoAnualMeiFormViewModel
    {
        public MeiDeclaracaoAnual Declaracao { get; set; } = new();
        public MeiConfiguracao Configuracao { get; set; } = new();
        public decimal ReceitaSugeridaComercioIndustria { get; set; }
        public decimal ReceitaSugeridaServicos { get; set; }
        public decimal ReceitaSugeridaPrefeituras { get; set; }
        public decimal DespesasSugeridasAno { get; set; }
        public int QtdRelatoriosConcluidos { get; set; }
        public decimal LimiteAnualAplicavel { get; set; }
        public decimal ParcelaIsentaIrpf { get; set; }
        public decimal LucroTributavelIrpf { get; set; }
    }

    public class ResumoAnualMeiViewModel
    {
        public int Ano { get; set; }
        public MeiConfiguracao Configuracao { get; set; } = new();
        public decimal LimiteAnualAplicavel { get; set; }
        public decimal TotalPrefeiturasAno { get; set; }
        public decimal TotalRelatoriosAno { get; set; }
        public decimal TotalServicosSemNotaAno { get; set; }
        public decimal TotalServicosComNotaAno { get; set; }
        public decimal TotalConsolidadoTeto { get; set; }
        public decimal TotalDespesasAno { get; set; }
        public decimal TotalDasPagoAno { get; set; }
        public decimal ParcelaIsentaIrpf { get; set; }
        public decimal LucroLiquidoContabil { get; set; }
        public decimal ParcelaTributavelIrpf { get; set; }
        public MeiDeclaracaoAnual? DeclaracaoAnual { get; set; }
        public List<LinhaResumoMensalMeiDto> Meses { get; set; } = new();
    }

    public class LinhaResumoMensalMeiDto
    {
        public int Mes { get; set; }
        public string NomeMes { get; set; } = string.Empty;
        public decimal RecebimentosPrefeiturasMei { get; set; }
        public int QtdNotasEmitidas { get; set; }
        public int QtdRecebimentosMei { get; set; }
        public decimal ServicosSemNota { get; set; }
        public decimal ServicosComNota { get; set; }
        public decimal? TotalRelatorioMensal { get; set; }
        public StatusRelatorioMei? StatusRelatorio { get; set; }
        public decimal DespesasComprovadas { get; set; }
        public bool? DasPago { get; set; }
        public decimal? ValorDas { get; set; }
        public List<Prefeitura> ReceitasDoMes { get; set; } = new();
        public List<Lancamento> DespesasDoMes { get; set; } = new();
    }
}
