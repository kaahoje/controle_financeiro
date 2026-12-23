using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using GestorContas.Web.Data;
using GestorContas.Web.Models;
using GestorContas.Web.Services.Seguranca;

namespace GestorContas.Web.Controllers
{
    [AllowAnonymous]
    public class AuthController : Controller
    {
        private const string SessionSetupSecretKey = "2FA_Setup_Secret";
        private const string SessionSetupMasterKey = "2FA_Setup_Master";

        private readonly AppDbContext _context;
        private readonly IDoisFatoresService _doisFatores;

        public AuthController(AppDbContext context, IDoisFatoresService doisFatores)
        {
            _context = context;
            _doisFatores = doisFatores;
        }

        [HttpGet]
        public async Task<IActionResult> Login(string? returnUrl = null)
        {
            var config = await _context.Seguranca2Fa.AsNoTracking().FirstOrDefaultAsync(x => x.Ativo);
            if (config == null)
            {
                return RedirectToAction(nameof(Configurar), new { returnUrl });
            }

            if (User.Identity?.IsAuthenticated == true)
            {
                return RedirecionarSeguro(returnUrl);
            }

            ViewBag.ReturnUrl = returnUrl;
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Login(string modo, string? codigoTotp, string? senhaMestra, string? returnUrl = null)
        {
            var config = await _context.Seguranca2Fa.FirstOrDefaultAsync(x => x.Ativo);
            if (config == null)
            {
                return RedirectToAction(nameof(Configurar), new { returnUrl });
            }

            bool autenticado = false;

            if (string.Equals(modo, "mestra", StringComparison.OrdinalIgnoreCase))
            {
                autenticado = !string.IsNullOrWhiteSpace(senhaMestra) &&
                              _doisFatores.ValidarHashPosQuantico(senhaMestra.Trim(), config.SenhaMestraHash);
            }
            else
            {
                try
                {
                    var segredo = _doisFatores.DesprotegerSegredo(config.TotpSecretProtegido);
                    autenticado = !string.IsNullOrWhiteSpace(codigoTotp) &&
                                  _doisFatores.ValidarCodigoTotp(segredo, codigoTotp);
                }
                catch
                {
                    autenticado = false;
                }
            }

            if (!autenticado)
            {
                ViewBag.Erro = string.Equals(modo, "mestra", StringComparison.OrdinalIgnoreCase)
                    ? "Senha mestra inválida."
                    : "Código do Google Authenticator inválido ou expirado.";
                ViewBag.ModoAtivo = modo;
                ViewBag.ReturnUrl = returnUrl;
                return View();
            }

            config.UltimoAcesso = DateTime.Now;
            await _context.SaveChangesAsync();

            await EntrarComCookieAsync(string.Equals(modo, "mestra", StringComparison.OrdinalIgnoreCase) ? "SenhaMestra" : "GoogleAuthenticator");
            return RedirecionarSeguro(returnUrl);
        }

        [HttpGet]
        public async Task<IActionResult> Configurar(string? returnUrl = null)
        {
            var jaConfigurado = await _context.Seguranca2Fa.AsNoTracking().AnyAsync(x => x.Ativo);
            if (jaConfigurado)
            {
                return RedirectToAction(nameof(Login), new { returnUrl });
            }

            var segredo = HttpContext.Session.GetString(SessionSetupSecretKey);
            if (string.IsNullOrWhiteSpace(segredo))
            {
                segredo = _doisFatores.GerarSegredoTotpBase32();
                HttpContext.Session.SetString(SessionSetupSecretKey, segredo);
            }

            var senhaMestra = HttpContext.Session.GetString(SessionSetupMasterKey);
            if (string.IsNullOrWhiteSpace(senhaMestra))
            {
                senhaMestra = _doisFatores.GerarSenhaMestraForte(15);
                HttpContext.Session.SetString(SessionSetupMasterKey, senhaMestra);
            }

            ViewBag.SegredoBase32 = segredo;
            ViewBag.OtpAuthUri = _doisFatores.GerarUriGoogleAuthenticator(segredo, "Admin", "GestorContas");
            ViewBag.SenhaMestra = senhaMestra;
            ViewBag.ReturnUrl = returnUrl;

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Configurar(string codigoConfirmacao, bool confirmouSenhaMestra, string? returnUrl = null)
        {
            var jaConfigurado = await _context.Seguranca2Fa.AsNoTracking().AnyAsync(x => x.Ativo);
            if (jaConfigurado)
            {
                return RedirectToAction(nameof(Login), new { returnUrl });
            }

            var segredo = HttpContext.Session.GetString(SessionSetupSecretKey);
            var senhaMestra = HttpContext.Session.GetString(SessionSetupMasterKey);

            if (string.IsNullOrWhiteSpace(segredo) || string.IsNullOrWhiteSpace(senhaMestra))
            {
                return RedirectToAction(nameof(Configurar), new { returnUrl });
            }

            if (!confirmouSenhaMestra)
            {
                ViewBag.Erro = "Confirme que você salvou a senha mestra de 15 caracteres em local seguro.";
                ViewBag.SegredoBase32 = segredo;
                ViewBag.OtpAuthUri = _doisFatores.GerarUriGoogleAuthenticator(segredo, "Admin", "GestorContas");
                ViewBag.SenhaMestra = senhaMestra;
                ViewBag.ReturnUrl = returnUrl;
                return View();
            }

            if (!_doisFatores.ValidarCodigoTotp(segredo, codigoConfirmacao))
            {
                ViewBag.Erro = "Código do Google Authenticator inválido. Escaneie o QR Code novamente e digite o código atual de 6 dígitos.";
                ViewBag.SegredoBase32 = segredo;
                ViewBag.OtpAuthUri = _doisFatores.GerarUriGoogleAuthenticator(segredo, "Admin", "GestorContas");
                ViewBag.SenhaMestra = senhaMestra;
                ViewBag.ReturnUrl = returnUrl;
                return View();
            }

            var (hashPosQuantico, algoritmo) = _doisFatores.GerarHashPosQuantico(senhaMestra);
            var segredoProtegido = _doisFatores.ProtegerSegredo(segredo);

            var registro = new Seguranca2Fa
            {
                TotpSecretProtegido = segredoProtegido,
                SenhaMestraHash = hashPosQuantico,
                AlgoritmoCriptografia = algoritmo,
                Ativo = true,
                DataConfiguracao = DateTime.Now,
                UltimoAcesso = DateTime.Now
            };

            _context.Seguranca2Fa.Add(registro);
            await _context.SaveChangesAsync();

            HttpContext.Session.Remove(SessionSetupSecretKey);
            HttpContext.Session.Remove(SessionSetupMasterKey);

            await EntrarComCookieAsync("Setup2FA");
            TempData["MensagemSucesso"] = "Autenticação de dois fatores ativada com sucesso!";
            return RedirecionarSeguro(returnUrl);
        }

        [HttpPost]
        [Authorize]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            return RedirectToAction(nameof(Login));
        }

        private async Task EntrarComCookieAsync(string metodo)
        {
            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.Name, "Administrador"),
                new Claim("AuthMethod", metodo)
            };

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            var principal = new ClaimsPrincipal(identity);

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                principal,
                new AuthenticationProperties
                {
                    IsPersistent = true,
                    ExpiresUtc = DateTimeOffset.UtcNow.AddHours(12)
                });
        }

        private IActionResult RedirecionarSeguro(string? returnUrl)
        {
            if (!string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl))
            {
                return Redirect(returnUrl);
            }

            return RedirectToAction("Index", "Home");
        }
    }
}
