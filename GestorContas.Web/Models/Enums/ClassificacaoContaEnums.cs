using System.ComponentModel.DataAnnotations;

namespace GestorContas.Web.Models.Enums
{
    public enum ClassePatrimonialConta
    {
        [Display(Name = "Liquidez Operacional (Conta Corrente / Caixa)")]
        LiquidezOperacional = 1,

        [Display(Name = "Renda Fixa & Reserva (CDB / RDB / Tesouro)")]
        RendaFixaReserva = 2,

        [Display(Name = "Renda Variável & Cripto (Ações / FIIs / Cripto)")]
        RendaVariavelCripto = 3,

        [Display(Name = "Passivo / Crédito (Cartão de Crédito / Empréstimo)")]
        PassivoCredito = 4
    }

    public enum TitularidadeConta
    {
        [Display(Name = "Pessoa Física (PF)")]
        PessoaFisica = 1,

        [Display(Name = "Pessoa Jurídica / MEI (PJ)")]
        PessoaJuridica = 2
    }
}
