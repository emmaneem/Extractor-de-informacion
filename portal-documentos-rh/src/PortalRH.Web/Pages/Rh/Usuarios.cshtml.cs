using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using PortalRH.Web.Datos;
using PortalRH.Web.Seguridad;
using PortalRH.Web.Servicios;

namespace PortalRH.Web.Pages.Rh;

/// <summary>Todos los usuarios de RH tienen los mismos permisos, incluido administrar usuarios.</summary>
public class UsuariosModel(PortalDbContext db, UsuariosRH usuarios, Bitacora bitacora) : PageModel
{
    public List<UsuarioRH> Lista { get; private set; } = [];

    [BindProperty] public string? NuevoUsuario { get; set; }
    [BindProperty] public string? NuevoNombre { get; set; }
    [BindProperty] public string? NuevaContrasena { get; set; }
    [BindProperty] public string? ConfirmarContrasena { get; set; }

    public int UsuarioActual => User.UsuarioId();

    public async Task OnGetAsync() => await CargarAsync();

    private async Task CargarAsync() =>
        Lista = await db.UsuariosRH.AsNoTracking().OrderBy(u => u.Usuario).ToListAsync();

    public async Task<IActionResult> OnPostCrearAsync()
    {
        ModelState.Clear();
        if (UsuariosRH.ErrorUsuario(NuevoUsuario) is { } eu) ModelState.AddModelError(nameof(NuevoUsuario), eu);
        if (string.IsNullOrWhiteSpace(NuevoNombre)) ModelState.AddModelError(nameof(NuevoNombre), "Escribe el nombre.");
        if (UsuariosRH.ErrorContrasena(NuevaContrasena, ConfirmarContrasena) is { } ec) ModelState.AddModelError(nameof(NuevaContrasena), ec);

        if (ModelState.IsValid)
        {
            var (nuevo, error) = await usuarios.CrearAsync(NuevoUsuario!, NuevoNombre!, NuevaContrasena!);
            if (error is null)
            {
                bitacora.RegistrarRH(AccionesBitacora.UsuarioCreado, detalle: $"Usuario: {nuevo!.Usuario}");
                await db.SaveChangesAsync();
                TempData["Exito"] = $"Usuario \"{nuevo.Usuario}\" creado. Entrégale su contraseña en persona y pídele que la cambie en \"Mi cuenta\".";
                return RedirectToPage();
            }
            ModelState.AddModelError(nameof(NuevoUsuario), error);
        }
        NuevaContrasena = ConfirmarContrasena = null;
        await CargarAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostActivoAsync(int usuarioId, bool activo)
    {
        if (usuarioId == UsuarioActual)
        {
            TempData["Error"] = "No puedes desactivar tu propio usuario.";
            return RedirectToPage();
        }
        var u = await db.UsuariosRH.FindAsync(usuarioId);
        if (u is null) return NotFound();
        if (!activo && !await db.UsuariosRH.AnyAsync(x => x.Activo && x.Id != usuarioId))
        {
            TempData["Error"] = "Debe quedar al menos un usuario activo.";
            return RedirectToPage();
        }
        u.Activo = activo;
        u.SelloSeguridad = Guid.NewGuid().ToString("N"); // cierra sus sesiones abiertas
        bitacora.RegistrarRH(activo ? AccionesBitacora.UsuarioActivado : AccionesBitacora.UsuarioDesactivado, detalle: $"Usuario: {u.Usuario}");
        await db.SaveChangesAsync();
        TempData["Exito"] = activo ? $"\"{u.Usuario}\" activado." : $"\"{u.Usuario}\" desactivado; sus sesiones se cerraron.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostRestablecerAsync(int usuarioId, string? contrasena, string? confirmacion)
    {
        var u = await db.UsuariosRH.FindAsync(usuarioId);
        if (u is null) return NotFound();
        if (UsuariosRH.ErrorContrasena(contrasena, confirmacion) is { } error)
        {
            TempData["Error"] = error;
            return RedirectToPage();
        }
        usuarios.FijarContrasena(u, contrasena!);
        bitacora.RegistrarRH(AccionesBitacora.ContrasenaRestablecida, detalle: $"Usuario: {u.Usuario}");
        await db.SaveChangesAsync();
        TempData["Exito"] = u.Id == UsuarioActual
            ? "Tu contraseña cambió. Vuelve a entrar."
            : $"Contraseña de \"{u.Usuario}\" restablecida; sus sesiones se cerraron.";
        return RedirectToPage();
    }
}
