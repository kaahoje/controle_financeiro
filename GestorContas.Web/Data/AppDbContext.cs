using Microsoft.EntityFrameworkCore;
using GestorContas.Web.Models;
using GestorContas.Web.Models.Mei;
using GestorContas.Web.Models.Patrimonio;
using GestorContas.Web.Models.Projecao;

namespace GestorContas.Web.Data
{
    public class AppDbContext : DbContext
    {
        public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
        {
        }


        public DbSet<Lancamento> Lancamentos { get; set; } = null!;
        public DbSet<Categoria> Categorias { get; set; } = null!;
        public DbSet<Conta> Contas { get; set; } = null!;
        public DbSet<Prefeitura> Prefeituras { get; set; } = null!;
        public DbSet<Cliente> Clientes { get; set; } = null!;
        public DbSet<Seguranca2Fa> Seguranca2Fa { get; set; } = null!;

        public DbSet<MeiConfiguracao> MeiConfiguracoes { get; set; } = null!;
        public DbSet<MeiRelatorioMensal> MeiRelatoriosMensais { get; set; } = null!;
        public DbSet<MeiDasMensal> MeiDasMensais { get; set; } = null!;
        public DbSet<MeiDeclaracaoAnual> MeiDeclaracoesAnuais { get; set; } = null!;
        public DbSet<MeiCertidaoRegularidade> MeiCertidoesRegularidade { get; set; } = null!;
        public DbSet<MeiChecklistItemMensal> MeiChecklistItensMensais { get; set; } = null!;
        public DbSet<ProjecaoConfiguracao> ProjecaoConfiguracoes { get; set; } = null!;
        public DbSet<ElementoProjecaoFuturo> ElementosProjecaoFuturo { get; set; } = null!;
        public DbSet<BemDireitoPatrimonial> BensDireitosPatrimoniais { get; set; } = null!;
        public DbSet<SaldoFechamentoAnualConta> SaldosFechamentoAnualContas { get; set; } = null!;
        public DbSet<IrpfConfiguracaoAnual> IrpfConfiguracoesAnuais { get; set; } = null!;
        public DbSet<IrpfInformeRendimentoAnual> IrpfInformesRendimentosAnuais { get; set; } = null!;

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            // Configure the decimal precision for the Valor property
            modelBuilder.Entity<Lancamento>()
                .Property(l => l.Valor)
                .HasPrecision(18, 2);

            // DescricaoNoExtrato não deve ser alterada em edições futuras (not.update)
            modelBuilder.Entity<Lancamento>()
                .Property(l => l.DescricaoNoExtrato)
                .Metadata.SetAfterSaveBehavior(Microsoft.EntityFrameworkCore.Metadata.PropertySaveBehavior.Ignore);

            // Configure the decimal precision for SaldoInicial in Conta
            modelBuilder.Entity<Conta>()
                .Property(c => c.SaldoInicial)
                .HasPrecision(18, 2);

            modelBuilder.Entity<Prefeitura>()
                .Property(p => p.Valor)
                .HasPrecision(18, 2);

            modelBuilder.Entity<Prefeitura>()
                .HasOne(p => p.Cliente)
                .WithMany(c => c.Prefeituras)
                .HasForeignKey(p => p.ClienteId)
                .OnDelete(DeleteBehavior.SetNull);

            modelBuilder.Entity<MeiConfiguracao>(e =>
            {
                e.Property(x => x.LimiteAnualFaturamento).HasPrecision(18, 2);
                e.Property(x => x.ValorPadraoDas).HasPrecision(18, 2);
                e.HasOne(x => x.ContaPj)
                    .WithMany()
                    .HasForeignKey(x => x.ContaPjId)
                    .OnDelete(DeleteBehavior.SetNull);
                e.HasOne(x => x.CategoriaImpostoDas)
                    .WithMany()
                    .HasForeignKey(x => x.CategoriaImpostoDasId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            modelBuilder.Entity<MeiRelatorioMensal>(e =>
            {
                e.HasIndex(x => new { x.Ano, x.Mes }).IsUnique();
                e.Property(x => x.ComercioSemNota).HasPrecision(18, 2);
                e.Property(x => x.ComercioComNota).HasPrecision(18, 2);
                e.Property(x => x.IndustriaSemNota).HasPrecision(18, 2);
                e.Property(x => x.IndustriaComNota).HasPrecision(18, 2);
                e.Property(x => x.ServicosSemNota).HasPrecision(18, 2);
                e.Property(x => x.ServicosComNota).HasPrecision(18, 2);
                e.Property(x => x.TotalDespesasComprovadasMes).HasPrecision(18, 2);
            });

            modelBuilder.Entity<MeiDasMensal>(e =>
            {
                e.HasIndex(x => new { x.AnoCompetencia, x.MesCompetencia }).IsUnique();
                e.Property(x => x.ValorInss).HasPrecision(18, 2);
                e.Property(x => x.ValorIcms).HasPrecision(18, 2);
                e.Property(x => x.ValorIss).HasPrecision(18, 2);
                e.Property(x => x.MultaJuros).HasPrecision(18, 2);
                e.Property(x => x.ValorTotal).HasPrecision(18, 2);
                e.HasOne(x => x.LancamentoOrigem)
                    .WithMany()
                    .HasForeignKey(x => x.LancamentoOrigemId)
                    .OnDelete(DeleteBehavior.SetNull);
            });

            modelBuilder.Entity<MeiDeclaracaoAnual>(e =>
            {
                e.HasIndex(x => x.AnoCalendario).IsUnique();
                e.Property(x => x.ReceitaComercioIndustria).HasPrecision(18, 2);
                e.Property(x => x.ReceitaServicos).HasPrecision(18, 2);
                e.Property(x => x.ReceitaTotal).HasPrecision(18, 2);
                e.Property(x => x.DespesasComprovadasAno).HasPrecision(18, 2);
                e.Property(x => x.ValorDasExcesso).HasPrecision(18, 2);
            });

            modelBuilder.Entity<MeiChecklistItemMensal>()
                .HasIndex(x => new { x.Ano, x.Mes });

            // Seed initial data for Categorias
            modelBuilder.Entity<Categoria>().HasData(
                new Categoria { Id = 1, Nome = "Salário", TipoFluxo = Models.Enums.TipoFluxoCategoria.ReceitaOperacional, NaturezaOrcamentaria = Models.Enums.NaturezaOrcamentariaCategoria.Essencial },
                new Categoria { Id = 2, Nome = "Aluguel", NaturezaOrcamentaria = Models.Enums.NaturezaOrcamentariaCategoria.Essencial },
                new Categoria { Id = 3, Nome = "Energia", NaturezaOrcamentaria = Models.Enums.NaturezaOrcamentariaCategoria.Essencial },
                new Categoria { Id = 4, Nome = "Água", NaturezaOrcamentaria = Models.Enums.NaturezaOrcamentariaCategoria.Essencial },
                new Categoria { Id = 5, Nome = "Internet", NaturezaOrcamentaria = Models.Enums.NaturezaOrcamentariaCategoria.Essencial },
                new Categoria { Id = 6, Nome = "Mercado", NaturezaOrcamentaria = Models.Enums.NaturezaOrcamentariaCategoria.Essencial }
            );

            // Seed initial data for Contas
            modelBuilder.Entity<Conta>().HasData(
                new Conta { Id = 1, Nome = "Dinheiro", Descricao = "Dinheiro em espécie", SaldoInicial = 0, Ativa = true },
                new Conta { Id = 2, Nome = "Cartão de Crédito", Descricao = "Cartão de crédito principal", SaldoInicial = 0, Ativa = true, ClassePatrimonial = Models.Enums.ClassePatrimonialConta.PassivoCredito },
                new Conta { Id = 3, Nome = "Cartão de Débito", Descricao = "Cartão de débito", SaldoInicial = 0, Ativa = true },
                new Conta { Id = 4, Nome = "PIX", Descricao = "Transferências via PIX", SaldoInicial = 0, Ativa = true },
                new Conta { Id = 5, Nome = "Conta Corrente", Descricao = "Conta corrente bancária", SaldoInicial = 0, Ativa = true },
                new Conta { Id = 6, Nome = "Poupança", Descricao = "Conta poupança", SaldoInicial = 0, Ativa = true, ClassePatrimonial = Models.Enums.ClassePatrimonialConta.RendaFixaReserva }
            );

            modelBuilder.Entity<ProjecaoConfiguracao>(entity =>
            {
                entity.Property(e => e.RendaManualBase).HasColumnType("decimal(18,2)");
                entity.Property(e => e.DespesaManualBase).HasColumnType("decimal(18,2)");
                entity.Property(e => e.TaxaRendimentoMensalReal).HasColumnType("decimal(18,4)");
                entity.Property(e => e.FatorCenarioOtimistaRenda).HasColumnType("decimal(18,4)");
            });

            modelBuilder.Entity<ElementoProjecaoFuturo>(entity =>
            {
                entity.Property(e => e.ValorAlvo).HasColumnType("decimal(18,2)");
                entity.Property(e => e.CapitalInicialAlocado).HasColumnType("decimal(18,2)");
                entity.Property(e => e.AporteMensalPlanejado).HasColumnType("decimal(18,2)");
                entity.Property(e => e.ParcelaFinanciamentoPosConquista).HasColumnType("decimal(18,2)");
                entity.Property(e => e.EconomiaMensalPosConquista).HasColumnType("decimal(18,2)");
            });

            modelBuilder.Entity<BemDireitoPatrimonial>(entity =>
            {
                entity.Property(e => e.ValorCustoIrpf).HasColumnType("decimal(18,2)");
                entity.Property(e => e.ValorMercadoEstimado).HasColumnType("decimal(18,2)");
            });

            modelBuilder.Entity<SaldoFechamentoAnualConta>(entity =>
            {
                entity.HasIndex(e => new { e.ContaId, e.Ano }).IsUnique();
                entity.Property(e => e.SaldoEm31Dez).HasColumnType("decimal(18,2)");
            });

            modelBuilder.Entity<IrpfConfiguracaoAnual>(entity =>
            {
                entity.HasIndex(e => e.AnoCalendario).IsUnique();
            });

            modelBuilder.Entity<IrpfInformeRendimentoAnual>(entity =>
            {
                entity.Property(e => e.RendimentosTributaveisBrutos).HasColumnType("decimal(18,2)");
                entity.Property(e => e.PrevidenciaOficial).HasColumnType("decimal(18,2)");
                entity.Property(e => e.IrrfRetido).HasColumnType("decimal(18,2)");
                entity.Property(e => e.DecimoTerceiroLiquido).HasColumnType("decimal(18,2)");
                entity.Property(e => e.RendimentosIsentos).HasColumnType("decimal(18,2)");
            });

            base.OnModelCreating(modelBuilder);
        }
    }
}
