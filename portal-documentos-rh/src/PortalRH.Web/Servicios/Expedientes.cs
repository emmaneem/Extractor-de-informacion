using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PortalRH.Web.Configuracion;
using PortalRH.Web.Datos;

namespace PortalRH.Web.Servicios;

public sealed record DatosPersonales(string Nombres, string ApellidoPaterno, string? ApellidoMaterno, string Curp, string Rfc, string Nss);

/// <summary>Reglas del expediente de cada candidato.</summary>
public sealed class Expedientes(
    PortalDbContext db,
    Reloj reloj,
    Enlaces enlaces,
    Bitacora bitacora,
    IOptions<OpcionesPortal> opciones)
{
    // ---------- Enlace personal ----------

    public async Task<(Candidato Candidato, string Token)> CrearAsync(
        string nombreCompleto, string whatsApp, string correo, string vacante, int? creadoPorId)
    {
        var ahora = reloj.AhoraUtc;
        var token = Enlaces.NuevoToken();
        var candidato = new Candidato
        {
            NombreCompleto = Validaciones.LimpiarTexto(nombreCompleto, 150),
            WhatsApp = whatsApp,
            Correo = correo.Trim(),
            Vacante = Validaciones.LimpiarTexto(vacante, 150),
            TokenHash = Enlaces.Huella(token),
            EnlaceVenceUtc = enlaces.NuevoVencimiento(ahora),
            EnlaceActivo = true,
            CreadoUtc = ahora,
            ActualizadoUtc = ahora,
            CreadoPorId = creadoPorId,
        };
        db.Candidatos.Add(candidato);
        await db.SaveChangesAsync();
        bitacora.RegistrarRH(AccionesBitacora.AltaCandidato, candidato.Id);
        await db.SaveChangesAsync();
        return (candidato, token);
    }

    /// <summary>Devuelve el candidato solo si el enlace existe, está activo y no ha vencido.</summary>
    public async Task<Candidato?> BuscarPorTokenAsync(string? token)
    {
        if (!Enlaces.FormatoValido(token))
            return null;
        var huella = Enlaces.Huella(token!);
        var ahora = reloj.AhoraUtc;
        return await db.Candidatos
            .Include(c => c.Documentos)
            .FirstOrDefaultAsync(c => c.TokenHash == huella
                                      && c.EnlaceActivo
                                      && c.EnlaceVenceUtc > ahora
                                      && c.Estado == EstadoCandidato.EnProceso);
    }

    public async Task<string> RegenerarEnlaceAsync(Candidato c)
    {
        var token = Enlaces.NuevoToken();
        c.TokenHash = Enlaces.Huella(token);
        c.EnlaceVenceUtc = enlaces.NuevoVencimiento(reloj.AhoraUtc);
        c.EnlaceActivo = true;
        c.ActualizadoUtc = reloj.AhoraUtc;
        bitacora.RegistrarRH(AccionesBitacora.EnlaceGenerado, c.Id, "El enlace anterior dejó de funcionar");
        await db.SaveChangesAsync();
        return token;
    }

    public async Task ExtenderEnlaceAsync(Candidato c)
    {
        c.EnlaceVenceUtc = enlaces.Extender(c.EnlaceVenceUtc, reloj.AhoraUtc);
        c.EnlaceActivo = true;
        c.ActualizadoUtc = reloj.AhoraUtc;
        bitacora.RegistrarRH(AccionesBitacora.EnlaceExtendido, c.Id, $"Nuevo vencimiento: {reloj.FechaHora(c.EnlaceVenceUtc)}");
        await db.SaveChangesAsync();
    }

    public async Task DesactivarEnlaceAsync(Candidato c)
    {
        c.EnlaceActivo = false;
        c.ActualizadoUtc = reloj.AhoraUtc;
        bitacora.RegistrarRH(AccionesBitacora.EnlaceDesactivado, c.Id);
        await db.SaveChangesAsync();
    }

    // ---------- Acciones del colaborador ----------

    public async Task AceptarAvisoAsync(Candidato c)
    {
        if (c.AvisoAceptadoUtc is not null) return;
        c.AvisoAceptadoUtc = reloj.AhoraUtc;
        c.AvisoVersion = opciones.Value.AvisoPrivacidad.Version;
        c.ActualizadoUtc = reloj.AhoraUtc;
        bitacora.RegistrarColaborador(AccionesBitacora.ColaboradorAvisoAceptado, c.Id, $"Versión: {c.AvisoVersion}");
        await db.SaveChangesAsync();
    }

    public static Dictionary<string, string> ValidarDatos(DatosPersonales d)
    {
        var errores = new Dictionary<string, string>();
        void Agregar(string campo, string? error) { if (error is not null) errores[campo] = error; }
        Agregar(nameof(d.Nombres), Validaciones.ErrorNombre(d.Nombres, "tu nombre o nombres"));
        Agregar(nameof(d.ApellidoPaterno), Validaciones.ErrorNombre(d.ApellidoPaterno, "tu primer apellido"));
        Agregar(nameof(d.ApellidoMaterno), Validaciones.ErrorNombre(d.ApellidoMaterno, "tu segundo apellido", obligatorio: false));
        Agregar(nameof(d.Curp), Validaciones.ErrorCurp(d.Curp));
        Agregar(nameof(d.Rfc), Validaciones.ErrorRfc(d.Rfc));
        Agregar(nameof(d.Nss), Validaciones.ErrorNss(d.Nss));
        return errores;
    }

    public async Task GuardarDatosAsync(Candidato c, DatosPersonales d)
    {
        c.Nombres = Validaciones.LimpiarNombre(d.Nombres);
        c.ApellidoPaterno = Validaciones.LimpiarNombre(d.ApellidoPaterno);
        var materno = Validaciones.LimpiarNombre(d.ApellidoMaterno);
        c.ApellidoMaterno = materno.Length == 0 ? null : materno;
        c.Curp = Validaciones.Normalizar(d.Curp);
        c.Rfc = Validaciones.Normalizar(d.Rfc);
        c.Nss = Validaciones.Normalizar(d.Nss);
        c.DatosCapturadosUtc = reloj.AhoraUtc;
        c.ActualizadoUtc = reloj.AhoraUtc;
        bitacora.RegistrarColaborador(AccionesBitacora.ColaboradorDatosGuardados, c.Id);
        await db.SaveChangesAsync();
    }

    public static bool PuedeSubir(Candidato c, TipoDocumento tipo) =>
        c.Documentos.FirstOrDefault(d => d.Tipo == tipo)?.Estado != EstadoDocumento.Aprobado;

    /// <summary>Guarda el archivo; si ya había uno de ese tipo (no aprobado), lo reemplaza.</summary>
    public async Task GuardarDocumentoAsync(Candidato c, TipoDocumento tipo, ArchivoAceptado archivo)
    {
        if (!PuedeSubir(c, tipo))
            throw new InvalidOperationException("El documento ya fue aprobado.");

        var ahora = reloj.AhoraUtc;
        var existente = c.Documentos.FirstOrDefault(d => d.Tipo == tipo);
        var documento = existente ?? new Documento { CandidatoId = c.Id, Tipo = tipo };

        documento.NombreOriginal = archivo.NombreOriginal;
        documento.TipoContenido = archivo.TipoContenido;
        documento.Extension = archivo.Extension;
        documento.TamanoBytes = archivo.Datos.LongLength;
        documento.Sha256 = archivo.Sha256;
        documento.ConvertidoDeImagen = archivo.ConvertidoDeImagen;
        documento.Estado = EstadoDocumento.EnRevision;
        documento.MotivoRechazo = null;
        documento.RevisadoUtc = null;
        documento.RevisadoPorId = null;
        documento.SubidoUtc = ahora;

        if (existente is null)
        {
            documento.Contenido = new DocumentoContenido { Datos = archivo.Datos };
            c.Documentos.Add(documento);
        }
        else
        {
            // El archivo anterior se sobrescribe en la misma operación: no quedan dos versiones.
            var contenido = await db.DocumentosContenido.FirstOrDefaultAsync(x => x.DocumentoId == existente.Id);
            if (contenido is null)
                existente.Contenido = new DocumentoContenido { Datos = archivo.Datos };
            else
                contenido.Datos = archivo.Datos;
        }
        c.ActualizadoUtc = ahora;
        bitacora.RegistrarColaborador(AccionesBitacora.ColaboradorSubioDocumento, c.Id,
            Textos.NombreArchivo(tipo) + (existente is null ? "" : " (reemplazo)"));
        await db.SaveChangesAsync();
    }

    // ---------- Revisión de RH ----------

    public async Task AprobarAsync(Candidato c, Documento d, int usuarioId)
    {
        d.Estado = EstadoDocumento.Aprobado;
        d.MotivoRechazo = null;
        d.RevisadoUtc = reloj.AhoraUtc;
        d.RevisadoPorId = usuarioId;
        c.ActualizadoUtc = reloj.AhoraUtc;
        bitacora.RegistrarRH(AccionesBitacora.DocumentoAprobado, c.Id, Textos.NombreArchivo(d.Tipo));

        if (EstaCompleto(c) && c.EnlaceActivo)
        {
            c.EnlaceActivo = false;
            bitacora.RegistrarRH(AccionesBitacora.ExpedienteCompleto, c.Id);
        }
        await db.SaveChangesAsync();
    }

    public async Task RechazarAsync(Candidato c, Documento d, string motivo, int usuarioId)
    {
        d.Estado = EstadoDocumento.Rechazado;
        d.MotivoRechazo = Validaciones.LimpiarTexto(motivo, 500);
        d.RevisadoUtc = reloj.AhoraUtc;
        d.RevisadoPorId = usuarioId;
        c.ActualizadoUtc = reloj.AhoraUtc;
        bitacora.RegistrarRH(AccionesBitacora.DocumentoRechazado, c.Id, Textos.NombreArchivo(d.Tipo));
        await db.SaveChangesAsync();
    }

    public static bool EstaCompleto(Candidato c) =>
        c.DatosCapturadosUtc is not null
        && Textos.DocumentosRequeridos.All(t => c.Documentos.Any(d => d.Tipo == t && d.Estado == EstadoDocumento.Aprobado));

    public async Task MarcarContratadoAsync(Candidato c)
    {
        c.Estado = EstadoCandidato.Contratado;
        c.EnlaceActivo = false;
        c.ActualizadoUtc = reloj.AhoraUtc;
        bitacora.RegistrarRH(AccionesBitacora.MarcadoContratado, c.Id);
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Borra el expediente completo (datos y documentos). En la bitácora
    /// solo queda el número interno, quién lo borró y cuándo.
    /// </summary>
    public async Task EliminarAsync(Candidato c, bool porNoContratado)
    {
        var id = c.Id;
        db.Candidatos.Remove(c);
        bitacora.RegistrarRH(porNoContratado ? AccionesBitacora.NoContratadoEliminado : AccionesBitacora.ExpedienteEliminado, id);
        await db.SaveChangesAsync();
    }
}
