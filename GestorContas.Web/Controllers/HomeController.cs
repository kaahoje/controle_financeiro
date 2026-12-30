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
    private readonly GestorContas.Web.Services.Dashboard.IDashboardFinanceiroService _dashboardService;
    private readonly IConfiguration _configuration;

    public HomeController(
        ILogger<HomeController> logger,
        AppDbContext context,
        GestorContas.Web.Services.Diagnostico.IDiagnosticoFinanceiroService diagnosticoService,
        GestorContas.Web.Services.Dashboard.IDashboardFinanceiroService dashboardService,
        IConfiguration configuration)
    {
        _logger = logger;
        _context = context;
        _diagnosticoService = diagnosticoService;
        _dashboardService = dashboardService;
        _configuration = configuration;
    }

    [HttpGet]
    public IActionResult BaixarBackup()
    {
        var connectionString = _configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
            return BadRequest("Cópia de segurança indisponível no momento.");

        var csBuilder = new SqliteConnectionStringBuilder(connectionString);
        var sourcePath = csBuilder.DataSource;

        if (string.IsNullOrWhiteSpace(sourcePath) || !System.IO.File.Exists(sourcePath))
            return NotFound("Arquivo de dados não encontrado.");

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
        var mesReferencia = mes ?? DateTime.Today.Month;
        var anoReferencia = ano ?? DateTime.Today.Year;

        ViewBag.MesSelecionado = mesReferencia;
        ViewBag.AnoSelecionado = anoReferencia;

        var dashboard = await _dashboardService.ConstruirDashboardAsync(mesReferencia, anoReferencia);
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
