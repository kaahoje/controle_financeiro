using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using GestorContas.Web.Data;
using GestorContas.Web.Models;

namespace GestorContas.Web.Controllers
{
    public class ClientesController : Controller
    {
        private readonly AppDbContext _context;

        public ClientesController(AppDbContext context)
        {
            _context = context;
        }

        private bool IsAjaxRequest => Request.Headers["X-Requested-With"] == "XMLHttpRequest";

        public async Task<IActionResult> Index()
        {
            var clientes = await _context.Clientes
                .Include(c => c.Prefeituras)
                .OrderBy(c => c.Nome)
                .ToListAsync();
            return View(clientes);
        }

        public IActionResult Create()
        {
            if (IsAjaxRequest)
                return PartialView();

            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Create([Bind("Id,Nome,Ativo,ContabilizarNoMei")] Cliente cliente)
        {
            cliente.DataCadastro = DateTime.Now;
            if (ModelState.IsValid)
            {
                _context.Add(cliente);
                await _context.SaveChangesAsync();
                TempData["MensagemSucesso"] = "Cliente cadastrado com sucesso!";

                if (IsAjaxRequest)
                    return Json(new { success = true });

                return RedirectToAction(nameof(Index));
            }

            if (IsAjaxRequest)
                return PartialView(cliente);

            return View(cliente);
        }

        public async Task<IActionResult> Edit(int? id)
        {
            if (id == null) return NotFound();

            var cliente = await _context.Clientes.FindAsync(id);
            if (cliente == null) return NotFound();

            if (IsAjaxRequest)
                return PartialView(cliente);

            return View(cliente);
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Edit(int id, [Bind("Id,Nome,Ativo,ContabilizarNoMei")] Cliente cliente)
        {
            if (id != cliente.Id) return NotFound();

            if (ModelState.IsValid)
            {
                var original = await _context.Clientes.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);
                if (original == null) return NotFound();

                cliente.DataCadastro = original.DataCadastro;
                _context.Update(cliente);
                await _context.SaveChangesAsync();
                TempData["MensagemSucesso"] = "Cliente atualizado com sucesso!";

                if (IsAjaxRequest)
                    return Json(new { success = true });

                return RedirectToAction(nameof(Index));
            }

            if (IsAjaxRequest)
                return PartialView(cliente);

            return View(cliente);
        }

        public async Task<IActionResult> Delete(int? id)
        {
            if (id == null) return NotFound();

            var cliente = await _context.Clientes
                .Include(c => c.Prefeituras)
                .FirstOrDefaultAsync(c => c.Id == id);
            if (cliente == null) return NotFound();

            if (IsAjaxRequest)
                return PartialView(cliente);

            return View(cliente);
        }

        [HttpPost, ActionName("Delete")]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> DeleteConfirmed(int id)
        {
            var cliente = await _context.Clientes.FindAsync(id);
            if (cliente != null)
            {
                var vinculados = await _context.Prefeituras.Where(p => p.ClienteId == id).ToListAsync();
                foreach (var p in vinculados)
                {
                    p.ClienteId = null;
                }

                _context.Clientes.Remove(cliente);
                await _context.SaveChangesAsync();
                TempData["MensagemSucesso"] = "Cliente excluído com sucesso!";
            }

            if (IsAjaxRequest)
                return Json(new { success = true });

            return RedirectToAction(nameof(Index));
        }
    }
}
