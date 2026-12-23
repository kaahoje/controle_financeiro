using System.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using GestorContas.Web.Models;
using GestorContas.Web.Models.ViewModels;
using GestorContas.Web.Models.Enums;
using GestorContas.Web.Data;

namespace GestorContas.Web.Controllers;

public class HomeController : Controller
{
    private readonly ILogger<HomeController> _logger;
    private readonly AppDbContext _context;
    private readonly GestorContas.Web.Services.Diagnostico.IDiagnosticoFinanceiroService _diagnosticoService;
    private readonly IConfiguration _configuration;

    public HomeController(
        ILogger<HomeController> logger,
        AppDbContext context,
        GestorContas.Web.Services.Diagnostico.IDiagnosticoFinanceiroService diagnosticoService,
        IConfiguration configuration)
    {
        _logger = logger;
        _context = context;
        _diagnosticoService = diagnosticoService;
        _configuration = configuration;
    }

    [HttpGet]
    public IActionResult BaixarBackup()
    {
        var connectionString = _configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
            return BadRequest("String de conexão não configurada.");

        var csBuilder = new SqliteConnectionStringBuilder(connectionString);
        var sourcePath = csBuilder.DataSource;

        if (string.IsNullOrWhiteSpace(sourcePath) || !System.IO.File.Exists(sourcePath))
            return NotFound("Arquivo do banco de dados não encontrado.");

        var fileNameWithoutExt = Path.GetFileNameWithoutExtension(sourcePath);
        var extension = Path.GetExtension(sourcePath);
        var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
        var backupFileName = $"{fileNameWithoutExt}_{timestamp}{extension}";
        var tempPath = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}_{backupFileName}");

        try
        {
            using (var source = new SqliteConnection(connectionString))
            using (var destination = new SqliteConnection($"Data Source={tempPath}"))
            {
                source.Open();
                destination.Open();
                source.BackupDatabase(destination);
                SqliteConnection.ClearPool(destination);
            }

            var bytes = System.IO.File.ReadAllBytes(tempPath);
            Response.Headers["X-Backup-FileName"] = backupFileName;
            return File(bytes, "application/octet-stream", backupFileName);
        }
        finally
        {
            try
            {
                if (System.IO.File.Exists(tempPath))
                    System.IO.File.Delete(tempPath);
            }
            catch { }
        }
    }

    [HttpPost]
    public IActionResult FazerBackup()
    {
        try
        {
            var connectionString = _configuration.GetConnectionString("DefaultConnection");
            if (string.IsNullOrWhiteSpace(connectionString))
            {
                return Json(new { success = false, message = "String de conexão não configurada." });
            }

            var csBuilder = new SqliteConnectionStringBuilder(connectionString);
            var sourcePath = csBuilder.DataSource;

            if (string.IsNullOrWhiteSpace(sourcePath) || !System.IO.File.Exists(sourcePath))
            {
                return Json(new { success = false, message = "Arquivo do banco de dados não encontrado." });
            }

            var directory = Path.GetDirectoryName(sourcePath) ?? AppContext.BaseDirectory;
            var fileNameWithoutExt = Path.GetFileNameWithoutExtension(sourcePath);
            var extension = Path.GetExtension(sourcePath);
            var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var backupFileName = $"{fileNameWithoutExt}_{timestamp}{extension}";
            var backupPath = Path.Combine(directory, backupFileName);

            using (var source = new SqliteConnection(connectionString))
            using (var destination = new SqliteConnection($"Data Source={backupPath}"))
            {
                source.Open();
                destination.Open();
                source.BackupDatabase(destination);
                SqliteConnection.ClearPool(destination);
            }

            return Json(new
            {
                success = true,
                fileName = backupFileName,
                backupPath,
                message = $"Backup criado com sucesso: {backupFileName}"
            });
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Erro ao realizar backup do banco de dados.");
            return Json(new { success = false, message = $"Erro ao realizar backup: {ex.Message}" });
        }
    }

    public async Task<IActionResult> Diagnostico()
    {
        var diagnostico = await _diagnosticoService.GerarDiagnosticoCompletoAsync();
        return View(diagnostico);
    }

    [HttpGet]
    public async Task<IActionResult> DiagnosticoJson()
    {
        var diagnostico = await _diagnosticoService.GerarDiagnosticoCompletoAsync();
        return Json(diagnostico);
    }

    [HttpGet]
    public async Task<IActionResult> ObterSaldoDataCorteJson(DateTime dataCorte)
    {
        var dataLimite = dataCorte.Date.AddDays(1).AddTicks(-1);

        var contas = await _context.Contas
            .Include(c => c.Lancamentos)
            .Where(c => c.Ativa)
            .ToListAsync();

        var resultado = contas.Select(c =>
        {
            var ent = c.Lancamentos?.Where(l => l.Data <= dataLimite && l.Tipo == TipoLancamento.Entrada).Sum(l => l.Valor) ?? 0;
            var sai = c.Lancamentos?.Where(l => l.Data <= dataLimite && l.Tipo == TipoLancamento.Saida).Sum(l => l.Valor) ?? 0;
            var saldoNaData = c.SaldoInicial + ent - sai;

            return new
            {
                c.Id,
                c.Nome,
                c.SaldoInicial,
                c.ConsiderarNoDiagnostico,
                TotalEntradas = ent,
                TotalSaidas = sai,
                SaldoNaData = saldoNaData
            };
        }).ToList();

        var totalGeral = resultado.Where(x => x.ConsiderarNoDiagnostico).Sum(x => x.SaldoNaData);

        return Json(new { DataCorte = dataCorte.ToString("dd/MM/yyyy"), TotalGeral = totalGeral, Contas = resultado });
    }

    public async Task<IActionResult> Index(int? mes, int? ano)
    {
        var dashboard = new DashboardViewModel();
        
        // Determinar mês/ano a exibir
        var mesReferencia = mes ?? DateTime.Today.Month;
        var anoReferencia = ano ?? DateTime.Today.Year;
        var dataReferencia = new DateTime(anoReferencia, mesReferencia, 1);
        
        // Passar para ViewBag para o seletor
        ViewBag.MesSelecionado = mesReferencia;
        ViewBag.AnoSelecionado = anoReferencia;
        
        // 1. Calcular saldos das contas (Saldo Inicial + Entradas - Saídas)
        var contas = await _context.Contas
            .Include(c => c.Lancamentos)
            .Where(c => c.Ativa)
            .ToListAsync();

        foreach (var conta in contas)
        {
            var totalEntradas = conta.Lancamentos?
                .Where(l => l.Tipo == TipoLancamento.Entrada)
                .Sum(l => l.Valor) ?? 0;

            var totalSaidas = conta.Lancamentos?
                .Where(l => l.Tipo == TipoLancamento.Saida)
                .Sum(l => l.Valor) ?? 0;

            dashboard.Contas.Add(new ContaSaldoViewModel
            {
                Id = conta.Id,
                Nome = conta.Nome,
                Descricao = conta.Descricao,
                Ativa = conta.Ativa,
                Saldo = conta.SaldoInicial + totalEntradas - totalSaidas
            });
        }

        // 2. Resumo do Mês Selecionado
        var primeiroDiaMes = dataReferencia;
        var ultimoDiaMes = primeiroDiaMes.AddMonths(1).AddDays(-1);

        var lancamentosMes = await _context.Lancamentos
            .Include(l => l.Categoria)
            .Where(l => l.Data >= primeiroDiaMes && l.Data <= ultimoDiaMes)
            .ToListAsync();
        
        // Filtro para excluir categorias de transferência interna do resumo mensal (visão de resultado real)
        lancamentosMes = lancamentosMes
            .Where(x => x.Categoria?.ParaTransferencia == false)
            .ToList();
        
        dashboard.ResumoMensal = new ResumoMensalViewModel
        {
            MesAno = primeiroDiaMes,
            TotalEntradas = lancamentosMes
                .Where(l => l.Tipo == TipoLancamento.Entrada)
                .Sum(l => l.Valor),
            TotalSaidas = lancamentosMes
                .Where(l => l.Tipo == TipoLancamento.Saida)
                .Sum(l => l.Valor)
        };

        // 3. Gráfico de Entradas x Saídas (Mês Selecionado)
        dashboard.GraficoFluxoCaixa = new GraficoViewModel
        {
            Titulo = "Fluxo de Caixa (Mês Selecionado)",
            Labels = new List<string> { "Entradas", "Saídas" },
            Valores = new List<decimal> 
            { 
                dashboard.ResumoMensal.TotalEntradas, 
                dashboard.ResumoMensal.TotalSaidas 
            },
            Cores = new List<string> { "#198754", "#dc3545" } // Success (Green), Danger (Red)
        };

        // 4. Gráfico de Despesas por Categoria (Mês Selecionado)
        var gastosPorCategoriaQuery = _context.Lancamentos
            .Include(l => l.Categoria)
            .Where(l => !l.Categoria.ParaTransferencia)
            .Where(l => l.Tipo == TipoLancamento.Saida && 
                       l.Data >= primeiroDiaMes && 
                       l.Data <= ultimoDiaMes)
            .ToList()
            .GroupBy(l => new { l.Categoria.Id, l.Categoria.Nome })
            .Select(g => new CategoriaResumoViewModel 
            { 
                CategoriaId = g.Key.Id, 
                CategoriaNome = g.Key.Nome, 
                Total = g.Sum(l => l.Valor) 
            })
            .OrderByDescending(x => x.Total)
            .ToList();

        dashboard.DespesasPorCategoria = gastosPorCategoriaQuery;

        dashboard.GraficoDespesas = new GraficoViewModel
        {
            Titulo = "Top Despesas por Categoria",
            Labels = gastosPorCategoriaQuery.Take(10).Select(x => x.CategoriaNome).ToList(),
            Valores = gastosPorCategoriaQuery.Take(10).Select(x => x.Total).ToList(),
            Cores = new List<string> 
            { 
                "#0d6efd", "#6610f2", "#6f42c1", "#d63384", "#dc3545", 
                "#fd7e14", "#ffc107", "#198754", "#20c997", "#0dcaf0" 
            }
        };

        // 5. Gráfico de Evolução de Saldo (Últimos 6 meses)
        var fimPeriodo = DateTime.Today;
        var inicioPeriodo = fimPeriodo.AddMonths(-5); // 6 meses total
        inicioPeriodo = new DateTime(inicioPeriodo.Year, inicioPeriodo.Month, 1);

        var mesesLabels = new List<string>();
        for (int i = 0; i < 6; i++)
        {
            mesesLabels.Add(inicioPeriodo.AddMonths(i).ToString("MMM/yyyy"));
        }

        dashboard.GraficoEvolucaoSaldo = new GraficoViewModel
        {
            Titulo = "Evolução do Saldo (Últimos 6 meses)",
            Labels = mesesLabels,
            Datasets = new List<DatasetViewModel>()
        };

        var coresGrafico = new List<string> { "#0d6efd", "#198754", "#dc3545", "#ffc107", "#0dcaf0", "#6610f2", "#fd7e14", "#20c997" };
        int corIndex = 0;

        foreach (var conta in contas)
        {
            var dataset = new DatasetViewModel
            {
                Label = conta.Nome,
                Data = new List<decimal>(),
                BorderColor = coresGrafico[corIndex % coresGrafico.Count],
                BackgroundColor = coresGrafico[corIndex % coresGrafico.Count],
                Fill = false
            };
            corIndex++;

            for (int i = 0; i < 6; i++)
            {
                var dataReferenciaEvolucao = inicioPeriodo.AddMonths(i + 1).AddDays(-1); // Último dia do mês

                var totalEntradas = conta.Lancamentos?
                    .Where(l => l.Tipo == TipoLancamento.Entrada && l.Data <= dataReferenciaEvolucao)
                    .Sum(l => l.Valor) ?? 0;

                var totalSaidas = conta.Lancamentos?
                    .Where(l => l.Tipo == TipoLancamento.Saida && l.Data <= dataReferenciaEvolucao)
                    .Sum(l => l.Valor) ?? 0;

                dataset.Data.Add(conta.SaldoInicial + totalEntradas - totalSaidas);
            }

            dashboard.GraficoEvolucaoSaldo.Datasets.Add(dataset);
        }

        return View(dashboard);
    }

    public IActionResult Privacy()
    {
        return View();
    }

    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Error()
    {
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
