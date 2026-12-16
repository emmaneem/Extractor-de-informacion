using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PortalRH.Web.Configuracion;
using PortalRH.Web.Datos;

namespace PortalRH.Web.Seguridad;

public static class EsquemasSeguridad
{
    public const string RH = "PanelRH";
    public const string ClaimSello = "portalrh:sello";
    public const string PoliticaAcceso = "acceso";
    public const string PoliticaSubidas = "subidas";
}

/// <summary>Encabezados que le piden al navegador ser más estricto.</summary>
public sealed class EncabezadosSeguridad(RequestDelegate siguiente)
{
    private const string Csp =
        "default-src 'self'; img-src 'self' data:; style-src 'self'; script-src 'self'; " +
        "object-src 'none'; base-uri 'none'; frame-ancestors 'none'; form-action 'self'";

    public Task InvokeAsync(HttpContext http)
    {
        http.Response.OnStarting(() =>
        {
            var h = http.Response.Headers;
            h["X-Content-Type-Options"] = "nosniff";
            h["X-Frame-Options"] = "DENY";
            // Evita que la dirección (que puede llevar el token) se envíe a otros sitios.
            h["Referrer-Policy"] = "no-referrer";
            h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), payment=()";
            h["Cross-Origin-Opener-Policy"] = "same-origin";
            h["Cross-Origin-Resource-Policy"] = "same-origin";
            h.Remove("Server");
            h.Remove("X-Powered-By");

            var tipo = http.Response.ContentType ?? "";
            // El visor de PDF del navegador no funciona con algunas reglas CSP; los PDF ya se revisaron al subirlos.
            if (!tipo.StartsWith("application/pdf", StringComparison.OrdinalIgnoreCase))
                h["Content-Security-Policy"] = Csp;

            var esEstatico = http.Request.Path.StartsWithSegments("/css") || http.Request.Path.StartsWithSegments("/js");
            if (!esEstatico)
            {
                // Las páginas tienen datos personales: que el navegador no las guarde.
                h["Cache-Control"] = "no-store, max-age=0";
                h["Pragma"] = "no-cache";
            }
            return Task.CompletedTask;
        });
        return siguiente(http);
    }
}

/// <summary>
/// Si se configuran redes permitidas, el panel de RH solo responde desde ellas
/// (por ejemplo, la red de la oficina). Para cualquier otra dirección, el panel "no existe".
/// </summary>
public sealed class RestriccionRedPanel(RequestDelegate siguiente, IOptions<OpcionesPortal> opciones, ILogger<RestriccionRedPanel> log)
{
    private readonly IPNetwork[] _redes = Leer(opciones.Value.RedesPermitidasPanelRH, log);

    public Task InvokeAsync(HttpContext http)
    {
        if (_redes.Length > 0 && http.Request.Path.StartsWithSegments("/rh", StringComparison.OrdinalIgnoreCase))
        {
            var ip = http.Connection.RemoteIpAddress;
            if (ip is { IsIPv4MappedToIPv6: true }) ip = ip.MapToIPv4();
            if (ip is null || !_redes.Any(r => r.Contains(ip)))
            {
                http.Response.StatusCode = StatusCodes.Status404NotFound;
                return Task.CompletedTask;
            }
        }
        return siguiente(http);
    }

    private static IPNetwork[] Leer(IEnumerable<string> textos, ILogger log)
    {
        var lista = new List<IPNetwork>();
        foreach (var t in textos.Where(t => !string.IsNullOrWhiteSpace(t)))
        {
            if (IPNetwork.TryParse(t.Trim(), out var red))
                lista.Add(red);
            else if (IPAddress.TryParse(t.Trim(), out var unica))
                lista.Add(new IPNetwork(unica, unica.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork ? 32 : 128));
            else
                log.LogError("Red no válida en Portal:RedesPermitidasPanelRH: {Red}", t);
        }
        return [.. lista];
    }
}

/// <summary>
/// En cada visita al panel se confirma que el usuario siga activo y que su
/// contraseña no haya cambiado. Si no, se cierra su sesión.
/// </summary>
public static class ValidacionSesion
{
    public static async Task ValidarAsync(CookieValidatePrincipalContext contexto)
    {
        var id = contexto.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
        var sello = contexto.Principal?.FindFirstValue(EsquemasSeguridad.ClaimSello);
        if (!int.TryParse(id, out var usuarioId) || sello is null)
        {
            contexto.RejectPrincipal();
            return;
        }
        var db = contexto.HttpContext.RequestServices.GetRequiredService<PortalDbContext>();
        var valido = await db.UsuariosRH.AsNoTracking()
            .AnyAsync(u => u.Id == usuarioId && u.Activo && u.SelloSeguridad == sello);
        if (!valido)
        {
            contexto.RejectPrincipal();
            await contexto.HttpContext.SignOutAsync(EsquemasSeguridad.RH);
        }
    }

    public static ClaimsPrincipal CrearPrincipal(UsuarioRH usuario) =>
        new(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, usuario.Id.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            new Claim(ClaimTypes.Name, usuario.Usuario),
            new Claim(ClaimTypes.GivenName, usuario.Nombre),
            new Claim(EsquemasSeguridad.ClaimSello, usuario.SelloSeguridad),
        ], EsquemasSeguridad.RH));

    public static int UsuarioId(this ClaimsPrincipal principal) =>
        int.Parse(principal.FindFirstValue(ClaimTypes.NameIdentifier)!, System.Globalization.CultureInfo.InvariantCulture);
}
