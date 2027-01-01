using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllersWithViews();

// Configure SQLite
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
builder.Services.AddDbContext<GestorContas.Web.Data.AppDbContext>(options =>
    options.UseSqlite(connectionString));

// Add Conciliação Services & Strategy (DDD)
builder.Services.AddScoped<GestorContas.Web.Services.Conciliacao.IConciliacaoExtratoStrategy, GestorContas.Web.Services.Conciliacao.MatchExatoConciliacaoStrategy>();
builder.Services.AddScoped<GestorContas.Web.Services.Conciliacao.IConciliacaoBancariaService, GestorContas.Web.Services.Conciliacao.ConciliacaoBancariaService>();
builder.Services.AddScoped<GestorContas.Web.Services.Diagnostico.IDiagnosticoFinanceiroService, GestorContas.Web.Services.Diagnostico.DiagnosticoFinanceiroService>();
builder.Services.AddScoped<GestorContas.Web.Services.Dashboard.IDashboardFinanceiroService, GestorContas.Web.Services.Dashboard.DashboardFinanceiroService>();
builder.Services.AddScoped<GestorContas.Web.Services.Mei.IMeiObrigacoesService, GestorContas.Web.Services.Mei.MeiObrigacoesService>();
builder.Services.AddScoped<GestorContas.Web.Services.Projecao.IProjecaoFuturoService, GestorContas.Web.Services.Projecao.ProjecaoFuturoService>();
builder.Services.AddScoped<GestorContas.Web.Services.Balanco.IBalancoPatrimonialService, GestorContas.Web.Services.Balanco.BalancoPatrimonialService>();
builder.Services.AddScoped<GestorContas.Web.Services.Irpf.IIrpfDeclaracaoService, GestorContas.Web.Services.Irpf.IrpfDeclaracaoService>();

// Data Protection persistente (proteção do segredo TOTP entre reinícios do IIS)
var keysDir = Path.Combine(builder.Environment.ContentRootPath, "App_Data", "Keys");
Directory.CreateDirectory(keysDir);
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(keysDir))
    .SetApplicationName("GestorContas.Web");

builder.Services.AddScoped<GestorContas.Web.Services.Seguranca.IDoisFatoresService, GestorContas.Web.Services.Seguranca.DoisFatoresService>();

// Autenticação por Cookie + proteção global de todas as rotas (2FA obrigatório)
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Auth/Login";
        options.AccessDeniedPath = "/Auth/Login";
        options.Cookie.Name = "GestorContas.Auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Lax;
        options.ExpireTimeSpan = TimeSpan.FromHours(12);
        options.SlidingExpiration = true;
    });

builder.Services.AddAuthorization(options =>
{
    options.FallbackPolicy = new AuthorizationPolicyBuilder()
        .RequireAuthenticatedUser()
        .Build();
});

// Add session support
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromMinutes(30);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
});

var app = builder.Build();

// Configure the HTTP request pipeline.
//if (!app.Environment.IsDevelopment())
//{
//    app.UseExceptionHandler("/Home/Error");
//    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
//    app.UseHsts();
//}

//app.UseHttpsRedirection();
app.UseStaticFiles();
app.UseRouting();
app.UseSession();
app.UseAuthentication();
app.UseAuthorization();

// Ensure the database is created and apply migrations
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    try
    {
        var context = services.GetRequiredService<GestorContas.Web.Data.AppDbContext>();
        context.Database.EnsureCreated();

        // Garantir inclusão das novas colunas se ainda não existirem no SQLite existente
        try
        {
            context.Database.ExecuteSqlRaw(@"
                SELECT DescricaoNoExtrato FROM Lancamentos LIMIT 1;
            ");
        }
        catch
        {
            context.Database.ExecuteSqlRaw(@"
                ALTER TABLE Lancamentos ADD COLUMN DescricaoNoExtrato TEXT;
            ");
        }

        try
        {
            context.Database.ExecuteSqlRaw(@"
                SELECT ConsiderarNoDiagnostico FROM Contas LIMIT 1;
            ");
        }
        catch
        {
            context.Database.ExecuteSqlRaw(@"
                ALTER TABLE Contas ADD COLUMN ConsiderarNoDiagnostico INTEGER NOT NULL DEFAULT 1;
            ");
        }

        // Tabela de Segurança 2FA (Google Authenticator + Senha Mestra pós-quântica)
        context.Database.ExecuteSqlRaw(@"
            CREATE TABLE IF NOT EXISTS Seguranca2Fa (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                TotpSecretProtegido TEXT NOT NULL,
                SenhaMestraHash TEXT NOT NULL,
                AlgoritmoCriptografia TEXT NOT NULL,
                Ativo INTEGER NOT NULL DEFAULT 1,
                DataConfiguracao TEXT NOT NULL,
                UltimoAcesso TEXT NULL
            );
        ");

        // Tabela de Clientes para vínculo com Prefeituras
        context.Database.ExecuteSqlRaw(@"
            CREATE TABLE IF NOT EXISTS Clientes (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Nome TEXT NOT NULL,
                Ativo INTEGER NOT NULL DEFAULT 1,
                ContabilizarNoMei INTEGER NOT NULL DEFAULT 0,
                DataCadastro TEXT NOT NULL
            );
        ");

        // Coluna ContabilizarNoMei em Clientes (migração idempotente)
        try
        {
            context.Database.ExecuteSqlRaw("SELECT ContabilizarNoMei FROM Clientes LIMIT 1;");
        }
        catch
        {
            context.Database.ExecuteSqlRaw("ALTER TABLE Clientes ADD COLUMN ContabilizarNoMei INTEGER NOT NULL DEFAULT 0;");
            context.Database.ExecuteSqlRaw("UPDATE Clientes SET ContabilizarNoMei = 1 WHERE UPPER(Nome) LIKE '%WM%';");
        }

        // Coluna EhRetiradaLucro em Lancamentos (migração idempotente)
        try
        {
            context.Database.ExecuteSqlRaw("SELECT EhRetiradaLucro FROM Lancamentos LIMIT 1;");
        }
        catch
        {
            context.Database.ExecuteSqlRaw("ALTER TABLE Lancamentos ADD COLUMN EhRetiradaLucro INTEGER NOT NULL DEFAULT 0;");
        }

        // Coluna DiasToleranciaExtrato em Contas (migração idempotente)
        try
        {
            context.Database.ExecuteSqlRaw("SELECT DiasToleranciaExtrato FROM Contas LIMIT 1;");
        }
        catch
        {
            context.Database.ExecuteSqlRaw("ALTER TABLE Contas ADD COLUMN DiasToleranciaExtrato INTEGER NOT NULL DEFAULT 0;");
            context.Database.ExecuteSqlRaw("UPDATE Contas SET DiasToleranciaExtrato = 3 WHERE UPPER(Nome) LIKE '%BANESE%';");
            context.Database.ExecuteSqlRaw("UPDATE Contas SET DiasToleranciaExtrato = 1 WHERE Id = 7 OR UPPER(Nome) = 'C6 (PF)';");
        }

        // Coluna ArquivoRecibo em MeiDeclaracoesAnuais (migração idempotente)
        try
        {
            context.Database.ExecuteSqlRaw("SELECT ArquivoRecibo FROM MeiDeclaracoesAnuais LIMIT 1;");
        }
        catch
        {
            context.Database.ExecuteSqlRaw("ALTER TABLE MeiDeclaracoesAnuais ADD COLUMN ArquivoRecibo TEXT NULL;");
        }

        // Coluna MonitorarValidade em MeiCertidoesRegularidade (migração idempotente)
        try
        {
            context.Database.ExecuteSqlRaw("SELECT MonitorarValidade FROM MeiCertidoesRegularidade LIMIT 1;");
        }
        catch
        {
            context.Database.ExecuteSqlRaw("ALTER TABLE MeiCertidoesRegularidade ADD COLUMN MonitorarValidade INTEGER NOT NULL DEFAULT 0;");
        }

        // Colunas tipadas em Categorias: NaturezaOrcamentaria (1=Essencial, 2=Flexivel) e EhImpostoMei
        try
        {
            context.Database.ExecuteSqlRaw("SELECT NaturezaOrcamentaria FROM Categorias LIMIT 1;");
        }
        catch
        {
            context.Database.ExecuteSqlRaw("ALTER TABLE Categorias ADD COLUMN NaturezaOrcamentaria INTEGER NOT NULL DEFAULT 2;");
            context.Database.ExecuteSqlRaw("UPDATE Categorias SET NaturezaOrcamentaria = 1 WHERE Id IN (1, 2, 3, 4, 5, 6, 8, 9, 11, 15, 16, 17, 19, 20, 21, 22);");
        }

        try
        {
            context.Database.ExecuteSqlRaw("SELECT EhImpostoMei FROM Categorias LIMIT 1;");
        }
        catch
        {
            context.Database.ExecuteSqlRaw("ALTER TABLE Categorias ADD COLUMN EhImpostoMei INTEGER NOT NULL DEFAULT 0;");
            context.Database.ExecuteSqlRaw("UPDATE Categorias SET EhImpostoMei = 1 WHERE Id = 20;");
        }

        // Coluna TipoFluxo em Categorias (1=DespesaOperacional, 2=ReceitaOperacional, 3=ReembolsoOuRepasseTerceiros)
        try
        {
            context.Database.ExecuteSqlRaw("SELECT TipoFluxo FROM Categorias LIMIT 1;");
        }
        catch
        {
            context.Database.ExecuteSqlRaw("ALTER TABLE Categorias ADD COLUMN TipoFluxo INTEGER NOT NULL DEFAULT 1;");
            context.Database.ExecuteSqlRaw("UPDATE Categorias SET TipoFluxo = 2 WHERE Id IN (1, 26);");
        }

        if (!context.Categorias.Any(c => c.TipoFluxo == GestorContas.Web.Models.Enums.TipoFluxoCategoria.ReembolsoOuRepasseTerceiros))
        {
            context.Categorias.Add(new GestorContas.Web.Models.Categoria
            {
                Nome = "REEMBOLSO / REPASSE DE TERCEIROS",
                TipoFluxo = GestorContas.Web.Models.Enums.TipoFluxoCategoria.ReembolsoOuRepasseTerceiros,
                NaturezaOrcamentaria = GestorContas.Web.Models.Enums.NaturezaOrcamentariaCategoria.Flexivel,
                ParaTransferencia = false,
                EhImpostoMei = false
            });
            context.SaveChanges();
        }

        // Coluna EhReembolsoTerceiros em Lancamentos (migração idempotente + saneamento de repasses de terceiros 2026)
        try
        {
            context.Database.ExecuteSqlRaw("SELECT EhReembolsoTerceiros FROM Lancamentos LIMIT 1;");
        }
        catch
        {
            context.Database.ExecuteSqlRaw("ALTER TABLE Lancamentos ADD COLUMN EhReembolsoTerceiros INTEGER NOT NULL DEFAULT 0;");
            context.Database.ExecuteSqlRaw("UPDATE Lancamentos SET EhReembolsoTerceiros = 1 WHERE Id IN (62, 71, 93, 191, 392, 400, 412, 415, 542, 543, 561, 571, 572, 604, 651, 687, 946, 947, 950, 968, 1013);");
        }

        // Colunas FitIdOfx e ChaveOfx em Lancamentos (autenticidade OFX e eliminação de falsas duplicidades)
        try
        {
            context.Database.ExecuteSqlRaw("SELECT FitIdOfx, ChaveOfx FROM Lancamentos LIMIT 1;");
        }
        catch
        {
            try { context.Database.ExecuteSqlRaw("ALTER TABLE Lancamentos ADD COLUMN FitIdOfx TEXT NULL;"); } catch { }
            try { context.Database.ExecuteSqlRaw("ALTER TABLE Lancamentos ADD COLUMN ChaveOfx TEXT NULL;"); } catch { }
        }
        context.Database.ExecuteSqlRaw("CREATE INDEX IF NOT EXISTS IX_Lancamentos_ContaId_ChaveOfx ON Lancamentos (ContaId, ChaveOfx);");

        // Controle de migrações únicas de dados (não sobrescreve edições manuais futuras do usuário)
        context.Database.ExecuteSqlRaw(@"
            CREATE TABLE IF NOT EXISTS AppDataMigrations (
                Codigo TEXT PRIMARY KEY,
                DataAplicacao TEXT NOT NULL
            );
        ");
        var connMigr = context.Database.GetDbConnection();
        if (connMigr.State != System.Data.ConnectionState.Open) connMigr.Open();
        using (var cmdCheck = connMigr.CreateCommand())
        {
            cmdCheck.CommandText = "SELECT COUNT(1) FROM AppDataMigrations WHERE Codigo = '20261231_RepassesSaidaTerceiros_v1';";
            var jaAplicada = Convert.ToInt32(cmdCheck.ExecuteScalar()) > 0;
            if (!jaAplicada)
            {
                context.Database.ExecuteSqlRaw("UPDATE Lancamentos SET EhReembolsoTerceiros = 1 WHERE Id IN (377, 378, 379, 380, 381, 560, 653, 1017);");
                context.Database.ExecuteSqlRaw("INSERT INTO AppDataMigrations (Codigo, DataAplicacao) VALUES ('20261231_RepassesSaidaTerceiros_v1', datetime('now'));");
            }
        }
        using (var cmdEmp = connMigr.CreateCommand())
        {
            cmdEmp.CommandText = "SELECT COUNT(1) FROM AppDataMigrations WHERE Codigo = '20261231_IsolarCategoriasEmprestimo_v1';";
            var jaIsolouEmp = Convert.ToInt32(cmdEmp.ExecuteScalar()) > 0;
            if (!jaIsolouEmp)
            {
                context.Database.ExecuteSqlRaw("UPDATE Categorias SET TipoFluxo = 4 WHERE Id IN (15, 22);");
                context.Database.ExecuteSqlRaw("INSERT INTO AppDataMigrations (Codigo, DataAplicacao) VALUES ('20261231_IsolarCategoriasEmprestimo_v1', datetime('now'));");
            }
        }

        // Colunas tipadas em Contas: ClassePatrimonial (1=Liquidez, 2=RendaFixa, 3=VariavelCripto, 4=PassivoCredito) e Titularidade (1=PF, 2=PJ)
        try
        {
            context.Database.ExecuteSqlRaw("SELECT ClassePatrimonial FROM Contas LIMIT 1;");
        }
        catch
        {
            context.Database.ExecuteSqlRaw("ALTER TABLE Contas ADD COLUMN ClassePatrimonial INTEGER NOT NULL DEFAULT 1;");
            context.Database.ExecuteSqlRaw("UPDATE Contas SET ClassePatrimonial = 2 WHERE Id IN (10, 14, 16, 17, 20);");
            context.Database.ExecuteSqlRaw("UPDATE Contas SET ClassePatrimonial = 3 WHERE Id IN (13, 15);");
            context.Database.ExecuteSqlRaw("UPDATE Contas SET ClassePatrimonial = 4 WHERE Id IN (11, 19);");
        }

        try
        {
            context.Database.ExecuteSqlRaw("SELECT Titularidade FROM Contas LIMIT 1;");
        }
        catch
        {
            context.Database.ExecuteSqlRaw("ALTER TABLE Contas ADD COLUMN Titularidade INTEGER NOT NULL DEFAULT 1;");
            context.Database.ExecuteSqlRaw("UPDATE Contas SET Titularidade = 2 WHERE Id IN (5, 20);");
        }

        // Novas colunas em Prefeituras para vínculo com faturamento MEI, NFS-e, recebimento efetivo e cliente
        var colunasPrefeituras = new (string Nome, string Definicao)[]
        {
            ("ConsiderarNoFaturamentoMei", "INTEGER NOT NULL DEFAULT 1"),
            ("NotaFiscalEmitida", "INTEGER NOT NULL DEFAULT 0"),
            ("NumeroNotaFiscal", "TEXT NULL"),
            ("DataEmissaoNota", "TEXT NULL"),
            ("RecebidoEfetivamente", "INTEGER NOT NULL DEFAULT 0"),
            ("DataRecebimentoEfetivo", "TEXT NULL"),
            ("ClienteId", "INTEGER NULL"),
            ("ArquivoNotaFiscal", "TEXT NULL")
        };

        foreach (var (nomeCol, defCol) in colunasPrefeituras)
        {
            try
            {
                context.Database.ExecuteSqlRaw($"SELECT {nomeCol} FROM Prefeituras LIMIT 1;");
            }
            catch
            {
                context.Database.ExecuteSqlRaw($"ALTER TABLE Prefeituras ADD COLUMN {nomeCol} {defCol};");
            }
        }

        // Tabelas do módulo MEI (criação idempotente para bases SQLite já existentes)
        context.Database.ExecuteSqlRaw(@"
            CREATE TABLE IF NOT EXISTS MeiConfiguracoes (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Cnpj TEXT NULL,
                RazaoSocial TEXT NULL,
                NomeFantasia TEXT NULL,
                MunicipioUf TEXT NULL,
                InscricaoMunicipal TEXT NULL,
                TipoAtividade INTEGER NOT NULL DEFAULT 1,
                LimiteAnualFaturamento TEXT NOT NULL DEFAULT '81000',
                ValorPadraoDas TEXT NOT NULL DEFAULT '86.05',
                PossuiEmpregado INTEGER NOT NULL DEFAULT 0,
                DataAberturaCnpj TEXT NULL,
                ContaPjId INTEGER NULL,
                CategoriaImpostoDasId INTEGER NULL,
                DataAtualizacao TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS MeiRelatoriosMensais (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Mes INTEGER NOT NULL,
                Ano INTEGER NOT NULL,
                ComercioSemNota TEXT NOT NULL DEFAULT '0',
                ComercioComNota TEXT NOT NULL DEFAULT '0',
                IndustriaSemNota TEXT NOT NULL DEFAULT '0',
                IndustriaComNota TEXT NOT NULL DEFAULT '0',
                ServicosSemNota TEXT NOT NULL DEFAULT '0',
                ServicosComNota TEXT NOT NULL DEFAULT '0',
                LocalAssinatura TEXT NULL,
                DataPreenchimento TEXT NULL,
                NotasComprasAnexadas INTEGER NOT NULL DEFAULT 0,
                NotasVendasServicosAnexadas INTEGER NOT NULL DEFAULT 0,
                TotalDespesasComprovadasMes TEXT NOT NULL DEFAULT '0',
                Status INTEGER NOT NULL DEFAULT 0,
                Observacoes TEXT NULL,
                DataAtualizacao TEXT NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS IX_MeiRelatoriosMensais_Ano_Mes ON MeiRelatoriosMensais (Ano, Mes);

            CREATE TABLE IF NOT EXISTS MeiDasMensais (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                MesCompetencia INTEGER NOT NULL,
                AnoCompetencia INTEGER NOT NULL,
                DataVencimento TEXT NOT NULL,
                ValorInss TEXT NOT NULL DEFAULT '81.05',
                ValorIcms TEXT NOT NULL DEFAULT '0',
                ValorIss TEXT NOT NULL DEFAULT '5.00',
                MultaJuros TEXT NOT NULL DEFAULT '0',
                ValorTotal TEXT NOT NULL DEFAULT '86.05',
                Pago INTEGER NOT NULL DEFAULT 0,
                DataPagamento TEXT NULL,
                CodigoDocumentoOuPix TEXT NULL,
                Observacoes TEXT NULL,
                LancamentoOrigemId INTEGER NULL,
                DataAtualizacao TEXT NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS IX_MeiDasMensais_AnoCompetencia_MesCompetencia ON MeiDasMensais (AnoCompetencia, MesCompetencia);

            CREATE TABLE IF NOT EXISTS MeiDeclaracoesAnuais (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                AnoCalendario INTEGER NOT NULL,
                ReceitaComercioIndustria TEXT NOT NULL DEFAULT '0',
                ReceitaServicos TEXT NOT NULL DEFAULT '0',
                ReceitaTotal TEXT NOT NULL DEFAULT '0',
                DespesasComprovadasAno TEXT NOT NULL DEFAULT '0',
                TeveEmpregado INTEGER NOT NULL DEFAULT 0,
                Retificadora INTEGER NOT NULL DEFAULT 0,
                Transmitida INTEGER NOT NULL DEFAULT 0,
                DataTransmissao TEXT NULL,
                NumeroRecibo TEXT NULL,
                ValorDasExcesso TEXT NOT NULL DEFAULT '0',
                Observacoes TEXT NULL,
                DataAtualizacao TEXT NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS IX_MeiDeclaracoesAnuais_AnoCalendario ON MeiDeclaracoesAnuais (AnoCalendario);

            CREATE TABLE IF NOT EXISTS MeiCertidoesRegularidade (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                TipoDocumento TEXT NOT NULL,
                OrgaoEmissor TEXT NULL,
                CodigoControle TEXT NULL,
                DataEmissao TEXT NULL,
                DataValidade TEXT NULL,
                UrlPortalEmissao TEXT NULL,
                Observacoes TEXT NULL,
                MonitorarValidade INTEGER NOT NULL DEFAULT 0,
                DataAtualizacao TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS MeiChecklistItensMensais (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Mes INTEGER NOT NULL,
                Ano INTEGER NOT NULL,
                CodigoPadrao TEXT NULL,
                Titulo TEXT NOT NULL,
                Descricao TEXT NULL,
                Categoria INTEGER NOT NULL DEFAULT 8,
                DiaReferenciaVencimento INTEGER NULL,
                Concluido INTEGER NOT NULL DEFAULT 0,
                DataConclusao TEXT NULL,
                Personalizado INTEGER NOT NULL DEFAULT 0,
                Observacao TEXT NULL
            );
            CREATE INDEX IF NOT EXISTS IX_MeiChecklistItensMensais_Ano_Mes ON MeiChecklistItensMensais (Ano, Mes);

            CREATE TABLE IF NOT EXISTS ProjecaoConfiguracoes (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                HorizonteMeses INTEGER NOT NULL DEFAULT 60,
                EstrategiaRenda INTEGER NOT NULL DEFAULT 1,
                RendaManualBase TEXT NULL,
                EstrategiaDespesa INTEGER NOT NULL DEFAULT 1,
                DespesaManualBase TEXT NULL,
                TaxaRendimentoMensalReal TEXT NOT NULL DEFAULT '0.50',
                ReservaMinimaSegurancaMeses INTEGER NOT NULL DEFAULT 6,
                FatorCenarioOtimistaRenda TEXT NOT NULL DEFAULT '1.15',
                IncluirPassivosIsoladosNaMeta INTEGER NOT NULL DEFAULT 0,
                DataAtualizacao TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS ElementosProjecaoFuturo (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Titulo TEXT NOT NULL,
                Descricao TEXT NULL,
                Tipo INTEGER NOT NULL DEFAULT 1,
                CategoriaObjetivo INTEGER NOT NULL DEFAULT 1,
                Prioridade INTEGER NOT NULL DEFAULT 3,
                AtivoNoCenario INTEGER NOT NULL DEFAULT 1,
                ValorAlvo TEXT NOT NULL DEFAULT '0',
                CapitalInicialAlocado TEXT NOT NULL DEFAULT '0',
                AporteMensalPlanejado TEXT NOT NULL DEFAULT '0',
                PrazoMeses INTEGER NOT NULL DEFAULT 24,
                MesInicio INTEGER NOT NULL DEFAULT 1,
                ParcelaFinanciamentoPosConquista TEXT NOT NULL DEFAULT '0',
                PrazoFinanciamentoMeses INTEGER NOT NULL DEFAULT 0,
                EconomiaMensalPosConquista TEXT NOT NULL DEFAULT '0',
                DataCriacao TEXT NOT NULL,
                DataAtualizacao TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS BensDireitosPatrimoniais (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                Descricao TEXT NOT NULL,
                GrupoIrpf INTEGER NOT NULL DEFAULT 99,
                CodigoIrpf TEXT NOT NULL DEFAULT '01',
                Titularidade INTEGER NOT NULL DEFAULT 1,
                CnpjRelacionado TEXT NULL,
                DiscriminacaoIrpf TEXT NULL,
                AnoAquisicao INTEGER NOT NULL,
                AnoBaixa INTEGER NULL,
                ValorCustoIrpf TEXT NOT NULL DEFAULT '0',
                ValorMercadoEstimado TEXT NOT NULL DEFAULT '0',
                DataAtualizacao TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS SaldosFechamentoAnualContas (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                ContaId INTEGER NOT NULL,
                Ano INTEGER NOT NULL,
                SaldoEm31Dez TEXT NOT NULL DEFAULT '0',
                Observacao TEXT NULL,
                DataAtualizacao TEXT NOT NULL,
                UNIQUE (ContaId, Ano)
            );

            CREATE TABLE IF NOT EXISTS IrpfConfiguracoesAnuais (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                AnoCalendario INTEGER NOT NULL UNIQUE,
                QuantidadeDependentes INTEGER NOT NULL DEFAULT 0,
                Observacoes TEXT NULL,
                DataAtualizacao TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS IrpfInformesRendimentosAnuais (
                Id INTEGER PRIMARY KEY AUTOINCREMENT,
                AnoCalendario INTEGER NOT NULL,
                NomeFontePagadora TEXT NOT NULL,
                CnpjFontePagadora TEXT NULL,
                RendimentosTributaveisBrutos TEXT NOT NULL DEFAULT '0',
                PrevidenciaOficial TEXT NOT NULL DEFAULT '0',
                IrrfRetido TEXT NOT NULL DEFAULT '0',
                DecimoTerceiroLiquido TEXT NOT NULL DEFAULT '0',
                RendimentosIsentos TEXT NOT NULL DEFAULT '0',
                DataAtualizacao TEXT NOT NULL
            );
        ");

        // Colunas fiscais IRPF em Categorias e Lancamentos (migração idempotente)
        try
        {
            context.Database.ExecuteSqlRaw("SELECT NaturezaFiscalIrpf FROM Categorias LIMIT 1;");
        }
        catch
        {
            context.Database.ExecuteSqlRaw("ALTER TABLE Categorias ADD COLUMN NaturezaFiscalIrpf INTEGER NOT NULL DEFAULT 0;");
            context.Database.ExecuteSqlRaw("UPDATE Categorias SET NaturezaFiscalIrpf = 1 WHERE Id = 1;");
            context.Database.ExecuteSqlRaw("UPDATE Categorias SET NaturezaFiscalIrpf = 4 WHERE Id = 16;");
            context.Database.ExecuteSqlRaw("UPDATE Categorias SET NaturezaFiscalIrpf = 5 WHERE Id = 19;");
            context.Database.ExecuteSqlRaw("UPDATE Categorias SET NaturezaFiscalIrpf = 2 WHERE Id = 26;");
        }

        try
        {
            context.Database.ExecuteSqlRaw("SELECT DedutivelIrpfConfirmado FROM Lancamentos LIMIT 1;");
        }
        catch
        {
            context.Database.ExecuteSqlRaw("ALTER TABLE Lancamentos ADD COLUMN DedutivelIrpfConfirmado INTEGER NOT NULL DEFAULT 0;");
        }

        if (!context.ProjecaoConfiguracoes.Any())
        {
            context.ProjecaoConfiguracoes.Add(new GestorContas.Web.Models.Projecao.ProjecaoConfiguracao
            {
                HorizonteMeses = 60,
                EstrategiaRenda = GestorContas.Web.Models.Projecao.EstrategiaProjecaoRenda.MedianaAparada6Meses,
                EstrategiaDespesa = GestorContas.Web.Models.Projecao.EstrategiaProjecaoDespesa.Media6Meses,
                TaxaRendimentoMensalReal = 0.50m,
                ReservaMinimaSegurancaMeses = 6,
                FatorCenarioOtimistaRenda = 1.15m,
                IncluirPassivosIsoladosNaMeta = false,
                DataAtualizacao = DateTime.UtcNow
            });
            context.SaveChanges();
        }

        // Colunas de referência (FK) em MeiConfiguracoes e MeiDasMensais para bases existentes
        try
        {
            context.Database.ExecuteSqlRaw("SELECT ContaPjId FROM MeiConfiguracoes LIMIT 1;");
        }
        catch
        {
            context.Database.ExecuteSqlRaw("ALTER TABLE MeiConfiguracoes ADD COLUMN ContaPjId INTEGER NULL;");
            context.Database.ExecuteSqlRaw("UPDATE MeiConfiguracoes SET ContaPjId = 5 WHERE ContaPjId IS NULL AND EXISTS (SELECT 1 FROM Contas WHERE Id = 5);");
        }

        try
        {
            context.Database.ExecuteSqlRaw("SELECT CategoriaImpostoDasId FROM MeiConfiguracoes LIMIT 1;");
        }
        catch
        {
            context.Database.ExecuteSqlRaw("ALTER TABLE MeiConfiguracoes ADD COLUMN CategoriaImpostoDasId INTEGER NULL;");
            context.Database.ExecuteSqlRaw("UPDATE MeiConfiguracoes SET CategoriaImpostoDasId = 20 WHERE CategoriaImpostoDasId IS NULL AND EXISTS (SELECT 1 FROM Categorias WHERE Id = 20);");
        }

        try
        {
            context.Database.ExecuteSqlRaw("SELECT LancamentoOrigemId FROM MeiDasMensais LIMIT 1;");
        }
        catch
        {
            context.Database.ExecuteSqlRaw("ALTER TABLE MeiDasMensais ADD COLUMN LancamentoOrigemId INTEGER NULL;");
            context.Database.ExecuteSqlRaw("DELETE FROM MeiDasMensais WHERE LancamentoOrigemId IS NULL AND Observacoes LIKE '[Auto-Extrato PJ]%';");
        }

        if (!context.MeiConfiguracoes.Any())
        {
            context.MeiConfiguracoes.Add(new GestorContas.Web.Models.Mei.MeiConfiguracao
            {
                TipoAtividade = GestorContas.Web.Models.Mei.TipoAtividadeMei.Servicos,
                LimiteAnualFaturamento = 81000m,
                ValorPadraoDas = 86.05m,
                PossuiEmpregado = false,
                ContaPjId = context.Contas.Any(c => c.Id == 5) ? 5 : null,
                CategoriaImpostoDasId = context.Categorias.Any(c => c.Id == 20) ? 20 : null,
                DataAtualizacao = DateTime.Now
            });
            context.SaveChanges();
        }

        if (!context.MeiCertidoesRegularidade.Any())
        {
            context.MeiCertidoesRegularidade.AddRange(
                new GestorContas.Web.Models.Mei.MeiCertidaoRegularidade
                {
                    TipoDocumento = "CND Federal / PGFN (Tributos Federais e Dívida Ativa)",
                    OrgaoEmissor = "Receita Federal / PGFN",
                    UrlPortalEmissao = "https://solucoes.receita.fazenda.gov.br/Servicos/certidaointernet/PJ/Emitir",
                    Observacoes = "Exigida mensalmente pelas prefeituras para liquidação de empenho/NFS-e.",
                    DataAtualizacao = DateTime.Now
                },
                new GestorContas.Web.Models.Mei.MeiCertidaoRegularidade
                {
                    TipoDocumento = "CRF - Certificado de Regularidade do FGTS",
                    OrgaoEmissor = "Caixa Econômica Federal",
                    UrlPortalEmissao = "https://consulta-crf.caixa.gov.br/consultacrf/pages/consultaEmpregador.jsf",
                    Observacoes = "Validade típica de 30 dias.",
                    DataAtualizacao = DateTime.Now
                },
                new GestorContas.Web.Models.Mei.MeiCertidaoRegularidade
                {
                    TipoDocumento = "CNDT - Certidão Negativa de Débitos Trabalhistas",
                    OrgaoEmissor = "Tribunal Superior do Trabalho (TST)",
                    UrlPortalEmissao = "https://www.tst.jus.br/certidao1",
                    Observacoes = "Validade de 180 dias.",
                    DataAtualizacao = DateTime.Now
                },
                new GestorContas.Web.Models.Mei.MeiCertidaoRegularidade
                {
                    TipoDocumento = "CND Estadual (SEFAZ)",
                    OrgaoEmissor = "Secretaria da Fazenda Estadual",
                    UrlPortalEmissao = "https://www.sefaz.se.gov.br/",
                    Observacoes = "Regularidade estadual exigida em contratos municipais.",
                    DataAtualizacao = DateTime.Now
                },
                new GestorContas.Web.Models.Mei.MeiCertidaoRegularidade
                {
                    TipoDocumento = "CND Municipal (Tributos Mobiliários / ISS)",
                    OrgaoEmissor = "Prefeitura Municipal Sede",
                    UrlPortalEmissao = "https://www.gov.br/empresas-e-negocios/pt-br/empreendedor",
                    Observacoes = "Regularidade junto à prefeitura do domicílio do MEI.",
                    DataAtualizacao = DateTime.Now
                },
                new GestorContas.Web.Models.Mei.MeiCertidaoRegularidade
                {
                    TipoDocumento = "CCMEI / Comprovante de Inscrição e Alvará",
                    OrgaoEmissor = "Portal do Empreendedor / Redesim",
                    UrlPortalEmissao = "https://www.gov.br/empresas-e-negocios/pt-br/empreendedor/servicos-para-mei/emissao-de-comprovante-ccmei",
                    Observacoes = "Documento cadastral atualizado do CNPJ MEI.",
                    DataAtualizacao = DateTime.Now
                }
            );
            context.SaveChanges();
        }
    }
    catch (Exception ex)
    {
        var logger = services.GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "An error occurred while creating/updating the database.");
    }
}

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
