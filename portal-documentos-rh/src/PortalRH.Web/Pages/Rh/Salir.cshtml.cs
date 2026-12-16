using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using PortalRH.Web.Datos;
using PortalRH.Web.Seguridad;
using PortalRH.Web.Servicios;

namespace PortalRH.Web.Pages.Rh;

public class SalirModel(Bitacora bitacora, PortalDbContext db) : PageModel
{
    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync()
    {
        bitacora.RegistrarRH(AccionesBitacora.CierreSesion);
        await db.SaveChangesAsync();
        await HttpContext.SignOutAsync(EsquemasSeguridad.RH);
        return Redirect("/rh/entrar");
    }
}
