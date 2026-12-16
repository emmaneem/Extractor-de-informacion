using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using PortalRH.Web.Seguridad;
using PortalRH.Web.Servicios;

namespace PortalRH.Web.Pages.Rh;

[EnableRateLimiting(EsquemasSeguridad.PoliticaAcceso)]
public class EntrarModel(UsuariosRH usuarios) : PageModel
{
    [BindProperty] public string? Usuario { get; set; }
    [BindProperty] public string? Contrasena { get; set; }
    public string? Error { get; private set; }

    public IActionResult OnGet()
    {
        if (User.Identity?.IsAuthenticated == true)
            return Redirect("/rh");
        return Page();
    }

    public async Task<IActionResult> OnPostAsync(string? volver)
    {
        var (resultado, usuario) = await usuarios.IniciarSesionAsync(Usuario, Contrasena);
        Contrasena = null;
        switch (resultado)
        {
            case ResultadoInicio.Bloqueado:
                Error = $"Por seguridad, la cuenta está bloqueada {UsuariosRH.DuracionBloqueo.TotalMinutes:0} minutos por varios intentos fallidos.";
                return Page();
            case ResultadoInicio.Incorrecto:
                Error = "Usuario o contraseña incorrectos.";
                return Page();
        }

        await HttpContext.SignInAsync(EsquemasSeguridad.RH, ValidacionSesion.CrearPrincipal(usuario!),
            new AuthenticationProperties { IsPersistent = false });

        // Solo se permite volver a direcciones del propio panel.
        if (!string.IsNullOrEmpty(volver) && Url.IsLocalUrl(volver) && volver.StartsWith("/rh", StringComparison.OrdinalIgnoreCase))
            return LocalRedirect(volver);
        return Redirect("/rh");
    }
}
