using System.Security.Claims;
using PortalRH.Web.Datos;

namespace PortalRH.Web.Servicios;

/// <summary>
/// Agrega movimientos a la bitácora. El registro se guarda junto con el
/// siguiente SaveChanges del mismo contexto, así la acción y su registro
/// quedan juntos o no quedan.
/// </summary>
public sealed class Bitacora(PortalDbContext db, Reloj reloj, IHttpContextAccessor http)
{
    public void RegistrarRH(string accion, int? candidatoId = null, string? detalle = null)
    {
        var contexto = http.HttpContext;
        var usuario = contexto?.User;
        int? usuarioId = int.TryParse(usuario?.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;
        db.Bitacora.Add(new RegistroBitacora
        {
            FechaUtc = reloj.AhoraUtc,
            UsuarioRHId = usuarioId,
            UsuarioRH = usuario?.Identity?.Name,
            Accion = accion,
            CandidatoId = candidatoId,
            Detalle = Recortar(detalle),
            Ip = contexto?.Connection.RemoteIpAddress?.ToString(),
        });
    }

    /// <summary>Para el inicio de sesión, cuando todavía no hay usuario en la sesión.</summary>
    public void RegistrarAcceso(string accion, UsuarioRH? usuario, string? detalle = null)
    {
        db.Bitacora.Add(new RegistroBitacora
        {
            FechaUtc = reloj.AhoraUtc,
            UsuarioRHId = usuario?.Id,
            UsuarioRH = usuario?.Usuario,
            Accion = accion,
            Detalle = Recortar(detalle),
            Ip = http.HttpContext?.Connection.RemoteIpAddress?.ToString(),
        });
    }

    /// <summary>Acciones del colaborador: no se guarda su IP ni datos personales.</summary>
    public void RegistrarColaborador(string accion, int candidatoId, string? detalle = null)
    {
        db.Bitacora.Add(new RegistroBitacora
        {
            FechaUtc = reloj.AhoraUtc,
            Accion = accion,
            CandidatoId = candidatoId,
            Detalle = Recortar(detalle),
        });
    }

    private static string? Recortar(string? texto) =>
        texto is { Length: > 500 } ? texto[..500] : texto;
}

public static class AccionesBitacora
{
    public const string InicioSesion = "Inicio de sesión";
    public const string InicioFallido = "Inicio de sesión fallido";
    public const string CuentaBloqueada = "Cuenta bloqueada temporalmente";
    public const string CierreSesion = "Cierre de sesión";
    public const string AltaCandidato = "Alta de candidato";
    public const string EnlaceGenerado = "Enlace nuevo generado";
    public const string EnlaceExtendido = "Enlace extendido";
    public const string EnlaceDesactivado = "Enlace desactivado";
    public const string DocumentoVisto = "Documento consultado";
    public const string DocumentoDescargado = "Documento descargado";
    public const string ExpedienteDescargado = "Expediente descargado (ZIP)";
    public const string DocumentoAprobado = "Documento aprobado";
    public const string DocumentoRechazado = "Documento rechazado";
    public const string ExpedienteCompleto = "Expediente completo (enlace cerrado)";
    public const string MarcadoContratado = "Marcado como contratado";
    public const string NoContratadoEliminado = "No contratado: expediente eliminado";
    public const string ExpedienteEliminado = "Expediente eliminado por RH";
    public const string UsuarioCreado = "Usuario de RH creado";
    public const string UsuarioActivado = "Usuario de RH activado";
    public const string UsuarioDesactivado = "Usuario de RH desactivado";
    public const string ContrasenaRestablecida = "Contraseña restablecida";
    public const string ContrasenaCambiada = "Contraseña cambiada";

    public const string ColaboradorAvisoAceptado = "Colaborador aceptó aviso de privacidad";
    public const string ColaboradorDatosGuardados = "Colaborador guardó sus datos";
    public const string ColaboradorSubioDocumento = "Colaborador subió documento";
}
