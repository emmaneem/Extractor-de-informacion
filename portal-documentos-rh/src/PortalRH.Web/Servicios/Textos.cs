using PortalRH.Web.Datos;

namespace PortalRH.Web.Servicios;

/// <summary>Textos que se muestran en pantalla para cada tipo y estado.</summary>
public static class Textos
{
    public static readonly TipoDocumento[] DocumentosRequeridos =
    [
        TipoDocumento.Ine,
        TipoDocumento.Curp,
        TipoDocumento.Rfc,
        TipoDocumento.Nss,
        TipoDocumento.ComprobanteDomicilio,
        TipoDocumento.Cv,
    ];

    public static string Nombre(TipoDocumento tipo) => tipo switch
    {
        TipoDocumento.Ine => "INE (frente y reverso)",
        TipoDocumento.Curp => "CURP",
        TipoDocumento.Rfc => "RFC",
        TipoDocumento.Nss => "Número de Seguridad Social (NSS)",
        TipoDocumento.ComprobanteDomicilio => "Comprobante de domicilio",
        TipoDocumento.Cv => "Currículum (CV)",
        _ => tipo.ToString(),
    };

    /// <summary>Nombre corto para archivos descargados.</summary>
    public static string NombreArchivo(TipoDocumento tipo) => tipo switch
    {
        TipoDocumento.Ine => "INE",
        TipoDocumento.Curp => "CURP",
        TipoDocumento.Rfc => "RFC",
        TipoDocumento.Nss => "NSS",
        TipoDocumento.ComprobanteDomicilio => "Comprobante_domicilio",
        TipoDocumento.Cv => "CV",
        _ => tipo.ToString(),
    };

    public static string Ayuda(TipoDocumento tipo) => tipo switch
    {
        TipoDocumento.Ine => "Un solo PDF con el frente y el reverso, escaneado con tu celular. Si no puedes escanear, sube 2 fotos (frente y reverso) y las unimos en un PDF.",
        TipoDocumento.Curp => "La constancia de tu CURP en PDF.",
        TipoDocumento.Rfc => "Tu constancia de situación fiscal u otro documento del SAT donde aparezca tu RFC.",
        TipoDocumento.Nss => "Un documento del IMSS donde aparezca tu Número de Seguridad Social.",
        TipoDocumento.ComprobanteDomicilio => "Recibo de luz, agua, teléfono u otro comprobante de tu domicilio.",
        TipoDocumento.Cv => "Tu currículum en PDF o Word.",
        _ => "",
    };

    public static string Estado(EstadoDocumento estado) => estado switch
    {
        EstadoDocumento.EnRevision => "En revisión",
        EstadoDocumento.Aprobado => "Aprobado",
        EstadoDocumento.Rechazado => "Rechazado",
        _ => estado.ToString(),
    };

    public static string ClaseEstado(EstadoDocumento? estado) => estado switch
    {
        EstadoDocumento.EnRevision => "etiqueta revision",
        EstadoDocumento.Aprobado => "etiqueta aprobado",
        EstadoDocumento.Rechazado => "etiqueta rechazado",
        _ => "etiqueta pendiente",
    };

    public static string Tamano(long bytes) => bytes switch
    {
        < 1024 => $"{bytes} B",
        < 1024 * 1024 => $"{bytes / 1024.0:0} KB",
        _ => $"{bytes / (1024.0 * 1024.0):0.0} MB",
    };
}
