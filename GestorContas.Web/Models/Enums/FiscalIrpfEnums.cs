using System.ComponentModel.DataAnnotations;

namespace GestorContas.Web.Models.Enums
{
    public enum NaturezaFiscalIrpfCategoria
    {
        [Display(Name = "Não aplicável ao IRPF (Consumo / Comum)")]
        NaoAplicavel = 0,

        [Display(Name = "Rendimento Tributável PF (Salário / Trabalho)")]
        RendimentoTributavelTrabalhoPf = 1,

        [Display(Name = "Rendimento Tributação Exclusiva (CDB / Tesouro / JCP)")]
        RendimentoTributacaoExclusivaInvestimento = 2,

        [Display(Name = "Rendimento Isento PF (Poupança / Dividendos)")]
        RendimentoIsentoPf = 3,

        [Display(Name = "Pagamentos Efetuados - Saúde / Médicas (Sem Teto)")]
        DespesaMedicaOdontologica = 4,

        [Display(Name = "Pagamentos Efetuados - Instrução / Educação (Com Teto)")]
        DespesaInstrucaoEducacao = 5,

        [Display(Name = "Previdência Oficial / PGBL Dedutível")]
        PrevidenciaDedutivel = 6
    }

    public enum GrupoBemIrpf
    {
        [Display(Name = "01 - Bens Imóveis")]
        BensImoveis = 1,

        [Display(Name = "02 - Bens Móveis (Veículos, etc.)")]
        BensMoveis = 2,

        [Display(Name = "03 - Participações Societárias / Ações")]
        ParticipacoesSocietarias = 3,

        [Display(Name = "04 - Aplicações e Investimentos (CDB, Tesouro)")]
        AplicacoesInvestimentos = 4,

        [Display(Name = "06 - Depósito à Vista e Numerário (Conta Corrente)")]
        DepositoVistaNumerario = 6,

        [Display(Name = "08 - Criptoativos")]
        Criptoativos = 8,

        [Display(Name = "99 - Outros Bens e Direitos")]
        OutrosBensDireitos = 99
    }
}
