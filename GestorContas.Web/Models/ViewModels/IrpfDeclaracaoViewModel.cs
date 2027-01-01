using GestorContas.Web.Models.Enums;
using GestorContas.Web.Models.Patrimonio;

namespace GestorContas.Web.Models.ViewModels
{
    public class IrpfDeclaracaoViewModel
    {
        public int AnoCalendario { get; set; }
        public int AnoExercicio => AnoCalendario + 1;
        public List<int> AnosDisponiveis { get; set; } = new();
        public IrpfConfiguracaoAnual ConfigAnual { get; set; } = new();

        // Bloco MEI -> IRPF
        public string? CnpjMei { get; set; }
        public string? RazaoSocialMei { get; set; }
        public decimal ReceitaBrutaMei { get; set; }
        public decimal DespesasComprovadasMei { get; set; }
        public decimal LucroLiquidoMei { get; set; }
        public decimal ParcelaIsentaMeiCod13 { get; set; }
        public decimal ParcelaTributavelMei { get; set; }
        public bool DasnTransmitida { get; set; }
        public string? ReciboDasn { get; set; }

        // Ficha 1: Rendimentos Tributáveis de PJ
        public List<IrpfInformeRendimentoAnual> InformesCadastrados { get; set; } = new();
        public decimal TotalSalariosLiquidosExtratoPf { get; set; }
        public List<LancamentoIrpfItemDto> LancamentosSalarioPf { get; set; } = new();
        public bool UsandoEstimativaExtratoPf { get; set; }
        public decimal TotalRendimentosTributaveisConsiderados { get; set; }
        public decimal TotalPrevidenciaOficial { get; set; }
        public decimal TotalIrrfRetido { get; set; }

        // Ficha 2: Rendimentos Isentos e Não Tributáveis
        public decimal OutrosIsentosExtratoPf { get; set; }
        public decimal TotalIsentosInformes { get; set; }
        public decimal TotalRendimentosIsentos { get; set; }

        // Ficha 3: Tributação Exclusiva / Definitiva
        public decimal TotalDecimoTerceiro { get; set; }
        public decimal TotalRendimentosAplicacoesExtrato { get; set; }

        // Ficha 4: Pagamentos Efetuados (Saúde & Educação)
        public List<LancamentoIrpfItemDto> LancamentosSaude { get; set; } = new();
        public decimal TotalSaudeBrutoCategoria { get; set; }
        public decimal TotalSaudeValidadoDedutivel { get; set; }

        public List<LancamentoIrpfItemDto> LancamentosEducacao { get; set; } = new();
        public decimal TotalEducacaoBrutoCategoria { get; set; }
        public decimal TotalEducacaoValidadoBruto { get; set; }
        public decimal TetoAnualEducacaoPorPessoa { get; set; } = 3561.50m;
        public decimal TotalEducacaoDedutivelAplicado { get; set; }

        // Ficha 5: Bens e Direitos
        public List<FichaBemDireitoIrpfDto> BensEDireitos { get; set; } = new();
        public decimal TotalBensAnterior { get; set; }
        public decimal TotalBensAtual { get; set; }
        public decimal SaldoInformativoContasPj { get; set; }

        // Ficha 6: Dívidas e Ônus Reais
        public List<FichaDividaIrpfDto> DividasEOnus { get; set; } = new();
        public decimal TotalDividasAnterior { get; set; }
        public decimal TotalDividasAtual { get; set; }

        // Simulador Comparativo (Completa vs Simplificada)
        public decimal DeducaoDependentes { get; set; }
        public decimal TotalDeducoesLegais { get; set; }
        public decimal BaseCalculoCompleta { get; set; }
        public decimal ImpostoBrutoCompleta { get; set; }
        public decimal SaldoImpostoCompleta { get; set; }

        public decimal DescontoSimplificado20 { get; set; }
        public decimal BaseCalculoSimplificada { get; set; }
        public decimal ImpostoBrutoSimplificada { get; set; }
        public decimal SaldoImpostoSimplificada { get; set; }

        public string ModeloRecomendado { get; set; } = "Simplificada";
        public decimal EconomiaModeloRecomendado { get; set; }

        public List<string> AlertasObrigatoriedadeEConsistencia { get; set; } = new();
    }

    public class LancamentoIrpfItemDto
    {
        public int LancamentoId { get; set; }
        public DateTime Data { get; set; }
        public string Descricao { get; set; } = string.Empty;
        public string ContaNome { get; set; } = string.Empty;
        public string CategoriaNome { get; set; } = string.Empty;
        public decimal Valor { get; set; }
        public bool DedutivelIrpfConfirmado { get; set; }
        public NaturezaFiscalIrpfCategoria NaturezaFiscal { get; set; }
    }

    public class FichaBemDireitoIrpfDto
    {
        public string GrupoCodigo { get; set; } = string.Empty;
        public string GrupoNome { get; set; } = string.Empty;
        public string Titulo { get; set; } = string.Empty;
        public string DiscriminacaoSugerida { get; set; } = string.Empty;
        public decimal SaldoAnterior { get; set; }
        public decimal SaldoAtual { get; set; }
        public bool DispensadoMenor140 { get; set; }
    }

    public class FichaDividaIrpfDto
    {
        public string Codigo { get; set; } = "16";
        public string Titulo { get; set; } = string.Empty;
        public string DiscriminacaoSugerida { get; set; } = string.Empty;
        public decimal SaldoAnterior { get; set; }
        public decimal SaldoAtual { get; set; }
        public decimal ValorPagoNoAno { get; set; }
        public bool ObrigatorioAcima5Mil { get; set; }
    }
}
