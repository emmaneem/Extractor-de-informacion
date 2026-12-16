using Microsoft.AspNetCore.DataProtection;
using PortalRH.Web.Datos;

namespace PortalRH.Web.Servicios;

/// <summary>
/// Al abrir su enlace, el colaborador recibe una cookie cifrada y se le
/// redirige a una dirección sin el token. Así el token no se queda en la
/// barra del navegador ni en el historial. En cada visita se vuelve a
/// comprobar contra la base de datos que el enlace siga activo y vigente.
/// </summary>
public sealed class AccesoColaborador(IDataProtectionProvider proveedor, Expedientes expedientes, IHostEnvironment entorno)
{
    public const string NombreCookie = "portalrh_acceso";
    private readonly IDataProtector _protector = proveedor.CreateProtector("PortalRH.AccesoColaborador.v1");

    public void Establecer(HttpContext http, string token)
    {
        http.Response.Cookies.Append(NombreCookie, _protector.Protect(token), new CookieOptions
        {
            HttpOnly = true,
            // Lax: el enlace llega desde WhatsApp (otro sitio) y debe funcionar al abrirlo.
            SameSite = SameSiteMode.Lax,
            Secure = !entorno.IsDevelopment() || http.Request.IsHttps,
            IsEssential = true,
            Path = "/",
            // Sin fecha: se borra al cerrar el navegador.
        });
    }

    public void Cerrar(HttpContext http) => http.Response.Cookies.Delete(NombreCookie);

    public async Task<Candidato?> ObtenerAsync(HttpContext http)
    {
        if (!http.Request.Cookies.TryGetValue(NombreCookie, out var valor) || string.IsNullOrEmpty(valor))
            return null;
        string token;
        try
        {
            token = _protector.Unprotect(valor);
        }
        catch (System.Security.Cryptography.CryptographicException)
        {
            return null;
        }
        return await expedientes.BuscarPorTokenAsync(token);
    }
}
