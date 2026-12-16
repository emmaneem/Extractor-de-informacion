using System.Buffers.Text;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Extensions.Options;
using PortalRH.Web.Configuracion;

namespace PortalRH.Web.Servicios;

/// <summary>
/// Enlaces personales. El token es un número aleatorio de 256 bits (imposible
/// de adivinar). En la base de datos solo se guarda su huella SHA-256: si alguien
/// copiara la base, no podría reconstruir los enlaces.
/// </summary>
public sealed class Enlaces(IOptions<OpcionesPortal> opciones)
{
    public const int LongitudToken = 43; // 32 bytes en Base64Url sin relleno

    public static string NuevoToken() => Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));

    public static bool FormatoValido(string? token) =>
        token is { Length: LongitudToken } && token.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

    public static byte[] Huella(string token) => SHA256.HashData(Encoding.ASCII.GetBytes(token));

    public string UrlPara(string token)
    {
        var baseUrl = opciones.Value.UrlPublica.TrimEnd('/');
        return $"{baseUrl}/c/{token}";
    }

    public DateTime NuevoVencimiento(DateTime ahoraUtc) => ahoraUtc.AddDays(opciones.Value.DiasVigenciaEnlace);

    /// <summary>Extiende a partir de hoy o del vencimiento actual, lo que sea más tarde.</summary>
    public DateTime Extender(DateTime venceUtc, DateTime ahoraUtc) =>
        (venceUtc > ahoraUtc ? venceUtc : ahoraUtc).AddDays(opciones.Value.DiasVigenciaEnlace);

    public int DiasVigencia => opciones.Value.DiasVigenciaEnlace;
}
