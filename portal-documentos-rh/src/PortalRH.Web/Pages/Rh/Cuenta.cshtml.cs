using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using PortalRH.Web.Datos;
using PortalRH.Web.Seguridad;
using PortalRH.Web.Servicios;

namespace PortalRH.Web.Pages.Rh;

public class CuentaModel(PortalDbContext db, UsuariosRH usuarios, Bitacora bitacora) : PageModel
{
    [BindProperty] public string? Actual { get; set; }
    [BindProperty] public string? Nueva { get; set; }
    [BindProperty] public string? Confirmar { get; set; }
    public string? Error { get; private set; }

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync()
    {
        var u = await db.UsuariosRH.FindAsync(User.UsuarioId());
        if (u is null) return Redirect("/rh/entrar");

        if (!usuarios.ContrasenaCorrecta(u, Actual))
            Error = "La contraseña actual no es correcta.";
        else if (UsuariosRH.ErrorContrasena(Nueva, Confirmar) is { } e)
            Error = e;
        else if (Nueva == Actual)
            Error = "La contraseña nueva debe ser distinta de la actual.";

        if (Error is not null)
        {
            Actual = Nueva = Confirmar = null;
            return Page();
        }

        usuarios.FijarContrasena(u, Nueva!);
        bitacora.RegistrarRH(AccionesBitacora.ContrasenaCambiada);
        await db.SaveChangesAsync();
        // La sesión actual se renueva con el sello nuevo; las demás sesiones se cierran.
        await HttpContext.SignInAsync(EsquemasSeguridad.RH, ValidacionSesion.CrearPrincipal(u));
        TempData["Exito"] = "Tu contraseña se cambió. Se cerraron tus sesiones en otros equipos.";
        return RedirectToPage();
    }
}
