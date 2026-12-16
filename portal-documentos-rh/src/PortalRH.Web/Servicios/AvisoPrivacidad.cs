using Microsoft.Extensions.Options;
using PortalRH.Web.Configuracion;

namespace PortalRH.Web.Servicios;

/// <summary>
/// Lee el aviso de privacidad desde un archivo de texto. Se muestra como
/// texto simple (sin HTML), dividido en párrafos por líneas en blanco.
/// </summary>
public sealed class AvisoPrivacidad(IOptions<OpcionesPortal> opciones, IWebHostEnvironment entorno)
{
    public string Version => opciones.Value.AvisoPrivacidad.Version;
    public string? Url => string.IsNullOrWhiteSpace(opciones.Value.AvisoPrivacidad.Url) ? null : opciones.Value.AvisoPrivacidad.Url;

    public IReadOnlyList<string> Parrafos()
    {
        var ruta = opciones.Value.AvisoPrivacidad.Archivo;
        if (!Path.IsPathRooted(ruta))
            ruta = Path.Combine(entorno.ContentRootPath, ruta);
        if (!File.Exists(ruta))
            return ["El aviso de privacidad no está disponible por el momento. Comunícate con Recursos Humanos antes de continuar."];

        var texto = File.ReadAllText(ruta).Replace("\r\n", "\n");
        return texto.Split("\n\n", StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }
}
