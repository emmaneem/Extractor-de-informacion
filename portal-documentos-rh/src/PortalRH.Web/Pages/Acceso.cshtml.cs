using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using PortalRH.Web.Seguridad;
using PortalRH.Web.Servicios;

namespace PortalRH.Web.Pages;

/// <summary>
/// Puerta de entrada del enlace personal (/c/token). Si el enlace es válido,
/// guarda el acceso en una cookie cifrada y redirige a /colaborador.
/// </summary>
[EnableRateLimiting(EsquemasSeguridad.PoliticaAcceso)]
public class AccesoModel(Expedientes expedientes, AccesoColaborador acceso) : PageModel
{
    public async Task<IActionResult> OnGetAsync(string? token)
    {
        var candidato = await expedientes.BuscarPorTokenAsync(token);
        if (candidato is null)
        {
            acceso.Cerrar(HttpContext);
            Response.StatusCode = StatusCodes.Status404NotFound;
            return Page();
        }
        acceso.Establecer(HttpContext, token!);
        return Redirect("/colaborador");
    }
}
