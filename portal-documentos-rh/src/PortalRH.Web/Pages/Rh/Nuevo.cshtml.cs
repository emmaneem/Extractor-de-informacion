using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using PortalRH.Web.Seguridad;
using PortalRH.Web.Servicios;

namespace PortalRH.Web.Pages.Rh;

public class NuevoModel(Expedientes expedientes) : PageModel
{
    [BindProperty] public string? NombreCompleto { get; set; }
    [BindProperty] public string? WhatsApp { get; set; }
    [BindProperty] public string? Correo { get; set; }
    [BindProperty] public string? Vacante { get; set; }

    public void OnGet() { }

    public async Task<IActionResult> OnPostAsync()
    {
        ModelState.Clear();
        var nombre = Validaciones.LimpiarTexto(NombreCompleto, 150);
        if (nombre.Length < 3)
            ModelState.AddModelError(nameof(NombreCompleto), "Escribe el nombre completo.");
        var whatsApp = Validaciones.NormalizarWhatsApp(WhatsApp, out var errorWhatsApp);
        if (errorWhatsApp is not null)
            ModelState.AddModelError(nameof(WhatsApp), errorWhatsApp);
        if (Validaciones.ErrorCorreo(Correo) is { } errorCorreo)
            ModelState.AddModelError(nameof(Correo), errorCorreo);
        var vacante = Validaciones.LimpiarTexto(Vacante, 150);
        if (vacante.Length < 2)
            ModelState.AddModelError(nameof(Vacante), "Escribe la vacante o puesto.");

        if (!ModelState.IsValid)
            return Page();

        var (candidato, token) = await expedientes.CrearAsync(nombre, whatsApp!, Correo!, vacante, User.UsuarioId());
        TempData["TokenNuevo"] = token;
        return Redirect($"/rh/enlace/{candidato.Id}");
    }
}
