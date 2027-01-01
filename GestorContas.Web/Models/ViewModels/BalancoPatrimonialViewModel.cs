using GestorContas.Web.Models;
using GestorContas.Web.Models.Enums;
using GestorContas.Web.Models.Patrimonio;

namespace GestorContas.Web.Models.ViewModels
{
    public class BalancoPatrimonialViewModel
    {
        public int AnoSelecionado { get; set; }
        public List<int> AnosDisponiveis { get; set; } = new();
        public DateTime DataCorteSelecionada { get; set; }

        public List<ResumoAnualBalancoDto> EvolucaoAnual { get; set; } = new();

        public ResumoAnualBalancoDto FechamentoAtual { get; set; } = new();
        public ResumoAnualBalancoDto? FechamentoAnterior { get; set; }

        public decimal VariacaoPlOperacionalValor { get; set; }
        public decimal? VariacaoPlOperacionalPct { get; set; }
        public decimal VariacaoPassivoIsoladoValor { get; set; }

        public decimal AtivosPf { get; set; }
        public decimal AtivosPj { get; set; }
        public decimal PlOperacionalPf { get; set; }
        public decimal PlOperacionalPj { get; set; }

        public List<LinhaContaBalancoDto> ContasAtivoLiquidez { get; set; } = new();
        public List<LinhaContaBalancoDto> ContasAtivoRendaFixa { get; set; } = new();
        public List<LinhaContaBalancoDto> ContasAtivoRendaVariavel { get; set; } = new();
        public List<LinhaContaBalancoDto> ContasPassivoOperacional { get; set; } = new();
        public List<LinhaContaBalancoDto> ContasIsoladas { get; set; } = new();

        public List<BemDireitoPatrimonial> BensImobilizadosVigentes { get; set; } = new();
        public List<Conta> TodasContas { get; set; } = new();

        // DRE Sintética do Ano Selecionado
        public decimal ReceitasPf { get; set; }
        public decimal ReceitasPj { get; set; }
        public decimal DespesasEssenciais { get; set; }
        public decimal DespesasFlexiveis { get; set; }
        public decimal ImpostosDasPj { get; set; }
        public decimal SuperavitOperacional { get; set; }
    }

    public class ResumoAnualBalancoDto
    {
        public int Ano { get; set; }
        public decimal AtivosLiquidez { get; set; }
        public decimal AtivosRendaFixa { get; set; }
        public decimal AtivosRendaVariavel { get; set; }
        public decimal AtivosBensImobilizados { get; set; }
        public decimal TotalAtivos => AtivosLiquidez + AtivosRendaFixa + AtivosRendaVariavel + AtivosBensImobilizados;
        public decimal PassivosOperacionais { get; set; }
        public decimal PatrimonioLiquidoOperacional => TotalAtivos - PassivosOperacionais;
        public decimal PassivosIsolados { get; set; }
        public decimal PatrimonioConsolidadoGlobal => PatrimonioLiquidoOperacional - PassivosIsolados;

        public decimal ReceitaOperacionalAno { get; set; }
        public decimal DespesaOperacionalAno { get; set; }
        public decimal ResultadoOperacionalAno => ReceitaOperacionalAno - DespesaOperacionalAno;
        public decimal FaturamentoMeiAno { get; set; }
    }

    public class LinhaContaBalancoDto
    {
        public int ContaId { get; set; }
        public string Nome { get; set; } = string.Empty;
        public TitularidadeConta Titularidade { get; set; }
        public ClassePatrimonialConta ClassePatrimonial { get; set; }
        public decimal SaldoAnoAnterior { get; set; }
        public decimal SaldoAnoSelecionado { get; set; }
        public decimal Variacao => SaldoAnoSelecionado - SaldoAnoAnterior;
        public decimal ParticipacaoPct { get; set; }
        public bool UsaSnapshotManual { get; set; }
        public string? ObservacaoSnapshot { get; set; }
    }
}
