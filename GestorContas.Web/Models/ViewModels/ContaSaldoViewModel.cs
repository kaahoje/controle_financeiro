
using System.ComponentModel.DataAnnotations;

namespace GestorContas.Web.Models.ViewModels
{
    public class ContaSaldoViewModel
    {
        public int Id { get; set; }
        public string Nome { get; set; } = string.Empty;

        [DisplayFormat(DataFormatString = "{0:C}")]
        public decimal Saldo { get; set; }

        public bool Ativa { get; set; }
        public string? Descricao { get; set; }

        public bool ConsiderarNoDiagnostico { get; set; } = true;
        public int DiasToleranciaExtrato { get; set; }
        public GestorContas.Web.Models.Enums.ClassePatrimonialConta ClassePatrimonialTipo { get; set; } = GestorContas.Web.Models.Enums.ClassePatrimonialConta.LiquidezOperacional;
        public GestorContas.Web.Models.Enums.TitularidadeConta Titularidade { get; set; } = GestorContas.Web.Models.Enums.TitularidadeConta.PessoaFisica;
        public string ClassePatrimonial { get; set; } = "Liquidez Operacional";
        public string IconeCss { get; set; } = "bi-wallet2";
        public string BadgeCss { get; set; } = "cf-badge-blue";
        public decimal ParticipacaoPercentual { get; set; }
    }
}
