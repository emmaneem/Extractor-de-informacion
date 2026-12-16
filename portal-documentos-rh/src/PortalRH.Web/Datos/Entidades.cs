namespace PortalRH.Web.Datos;

/// <summary>Documentos que se piden a cada colaborador.</summary>
public enum TipoDocumento
{
    Ine = 1,
    Curp = 2,
    Rfc = 3,
    Nss = 4,
    ComprobanteDomicilio = 5,
    Cv = 6,
}

public enum EstadoDocumento
{
    EnRevision = 1,
    Aprobado = 2,
    Rechazado = 3,
}

/// <summary>
/// Un candidato marcado como "no contratado" se elimina por completo,
/// por eso no existe ese estado.
/// </summary>
public enum EstadoCandidato
{
    EnProceso = 1,
    Contratado = 2,
}

public class Candidato
{
    public int Id { get; set; }

    // Datos capturados por RH al dar de alta.
    public string NombreCompleto { get; set; } = "";
    public string WhatsApp { get; set; } = "";
    public string Correo { get; set; } = "";
    public string Vacante { get; set; } = "";
    public EstadoCandidato Estado { get; set; } = EstadoCandidato.EnProceso;

    // Enlace personal. Solo se guarda la huella SHA-256 del token, nunca el token.
    public byte[] TokenHash { get; set; } = [];
    public DateTime EnlaceVenceUtc { get; set; }
    public bool EnlaceActivo { get; set; } = true;

    // Aviso de privacidad.
    public DateTime? AvisoAceptadoUtc { get; set; }
    public string? AvisoVersion { get; set; }

    // Datos personales capturados por el colaborador.
    public string? Nombres { get; set; }
    public string? ApellidoPaterno { get; set; }
    public string? ApellidoMaterno { get; set; }
    public string? Curp { get; set; }
    public string? Rfc { get; set; }
    public string? Nss { get; set; }
    public DateTime? DatosCapturadosUtc { get; set; }

    public DateTime CreadoUtc { get; set; }
    public int? CreadoPorId { get; set; }
    public DateTime ActualizadoUtc { get; set; }

    public List<Documento> Documentos { get; set; } = [];
}

public class Documento
{
    public int Id { get; set; }
    public int CandidatoId { get; set; }
    public Candidato? Candidato { get; set; }

    public TipoDocumento Tipo { get; set; }
    public string NombreOriginal { get; set; } = "";
    public string TipoContenido { get; set; } = "";
    public string Extension { get; set; } = "";
    public long TamanoBytes { get; set; }
    public string Sha256 { get; set; } = "";
    public bool ConvertidoDeImagen { get; set; }

    public EstadoDocumento Estado { get; set; } = EstadoDocumento.EnRevision;
    public string? MotivoRechazo { get; set; }
    public DateTime SubidoUtc { get; set; }
    public DateTime? RevisadoUtc { get; set; }
    public int? RevisadoPorId { get; set; }

    public DocumentoContenido? Contenido { get; set; }
}

/// <summary>
/// El archivo va en una tabla aparte para que las listas no carguen los bytes.
/// </summary>
public class DocumentoContenido
{
    public int DocumentoId { get; set; }
    public byte[] Datos { get; set; } = [];
}

public class UsuarioRH
{
    public int Id { get; set; }
    public string Usuario { get; set; } = "";
    public string Nombre { get; set; } = "";
    public string HashContrasena { get; set; } = "";
    /// <summary>Cambia al cambiar la contraseña o desactivar: cierra las sesiones abiertas.</summary>
    public string SelloSeguridad { get; set; } = Guid.NewGuid().ToString("N");
    public bool Activo { get; set; } = true;
    public int IntentosFallidos { get; set; }
    public DateTime? BloqueadoHastaUtc { get; set; }
    public DateTime CreadoUtc { get; set; }
    public DateTime? UltimoAccesoUtc { get; set; }
}

/// <summary>
/// Registro de acciones. No guarda datos personales del candidato
/// (ni nombre, ni CURP, etc.), solo su número interno, para que pueda
/// conservarse aunque el expediente se elimine.
/// </summary>
public class RegistroBitacora
{
    public long Id { get; set; }
    public DateTime FechaUtc { get; set; }
    public int? UsuarioRHId { get; set; }
    public string? UsuarioRH { get; set; }
    public string Accion { get; set; } = "";
    public int? CandidatoId { get; set; }
    public string? Detalle { get; set; }
    /// <summary>Solo se registra en acciones de usuarios de RH.</summary>
    public string? Ip { get; set; }
}
