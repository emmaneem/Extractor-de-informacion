namespace PortalRH.Web.Configuracion;

/// <summary>Sección "Portal" de appsettings.json.</summary>
public sealed class OpcionesPortal
{
    public const string Seccion = "Portal";

    /// <summary>Nombre que ve el colaborador en pantalla.</summary>
    public string NombreEmpresa { get; set; } = "Recursos Humanos";

    /// <summary>
    /// Dirección pública con la que se arman los enlaces, por ejemplo
    /// https://documentos.suempresa.com. No se toma del navegador para
    /// evitar que alguien altere los enlaces.
    /// </summary>
    public string UrlPublica { get; set; } = "";

    public int DiasVigenciaEnlace { get; set; } = 7;

    public string ZonaHoraria { get; set; } = "America/Mexico_City";

    public int TamanoMaximoArchivoMB { get; set; } = 10;

    /// <summary>
    /// Redes desde las que se permite abrir el panel de RH (formato CIDR,
    /// por ejemplo "192.168.1.0/24"). Vacío = desde cualquier lugar.
    /// </summary>
    public List<string> RedesPermitidasPanelRH { get; set; } = [];

    /// <summary>
    /// Carpeta donde se guardan las llaves que cifran las cookies.
    /// Vacío = la ubicación predeterminada del sistema.
    /// </summary>
    public string CarpetaLlaves { get; set; } = "";

    public OpcionesAviso AvisoPrivacidad { get; set; } = new();

    /// <summary>Intentos por minuto y por dirección IP para abrir enlaces o iniciar sesión.</summary>
    public int LimiteAccesosPorMinuto { get; set; } = 20;

    /// <summary>Visitas y envíos del colaborador cada 10 minutos por dirección IP.</summary>
    public int LimiteColaboradorPor10Minutos { get; set; } = 80;

    public long TamanoMaximoArchivoBytes => TamanoMaximoArchivoMB * 1024L * 1024L;
}

public sealed class OpcionesAviso
{
    /// <summary>Archivo de texto con el aviso, relativo a la carpeta de la aplicación.</summary>
    public string Archivo { get; set; } = "Avisos/aviso-privacidad.txt";

    /// <summary>Se guarda junto con la aceptación para saber qué versión aceptó cada persona.</summary>
    public string Version { get; set; } = "sin-version";

    /// <summary>Opcional: enlace a la versión publicada del aviso integral.</summary>
    public string Url { get; set; } = "";
}
