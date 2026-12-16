using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PortalRH.Web.Datos;

namespace PortalRH.Web.Servicios;

public enum ResultadoInicio { Correcto, Incorrecto, Bloqueado }

/// <summary>
/// Usuarios del panel de RH. Las contraseñas se guardan con PBKDF2
/// (el mismo método de ASP.NET Core Identity), nunca en texto.
/// </summary>
public sealed class UsuariosRH(PortalDbContext db, Reloj reloj, Bitacora bitacora)
{
    public const int LongitudMinima = 12;
    public const int IntentosAntesDeBloquear = 5;
    public static readonly TimeSpan DuracionBloqueo = TimeSpan.FromMinutes(15);

    private static readonly PasswordHasher<UsuarioRH> Hasher = new();

    // Hash de relleno: se usa cuando el usuario no existe, para que la
    // respuesta tarde lo mismo y no delate qué usuarios existen.
    private static readonly string HashFicticio = Hasher.HashPassword(new UsuarioRH(), Guid.NewGuid().ToString());

    public static string? ErrorContrasena(string? contrasena, string? confirmacion)
    {
        if (string.IsNullOrEmpty(contrasena) || contrasena.Length < LongitudMinima)
            return $"La contraseña debe tener al menos {LongitudMinima} caracteres.";
        if (contrasena.Length > 128)
            return "La contraseña es demasiado larga.";
        if (contrasena != confirmacion)
            return "Las contraseñas no coinciden.";
        if (contrasena.Distinct().Count() < 5)
            return "La contraseña es demasiado repetitiva.";
        return null;
    }

    public static string NormalizarUsuario(string? usuario) => (usuario ?? "").Trim().ToLowerInvariant();

    public static string? ErrorUsuario(string? usuario)
    {
        var u = NormalizarUsuario(usuario);
        if (u.Length is < 3 or > 50 || !u.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '_' or '-'))
            return "El usuario debe tener de 3 a 50 caracteres: letras sin acento, números, punto, guion o guion bajo.";
        return null;
    }

    public async Task<(UsuarioRH? Usuario, string? Error)> CrearAsync(string usuario, string nombre, string contrasena)
    {
        var u = NormalizarUsuario(usuario);
        if (await db.UsuariosRH.AnyAsync(x => x.Usuario == u))
            return (null, "Ya existe un usuario con ese nombre.");
        var nuevo = new UsuarioRH
        {
            Usuario = u,
            Nombre = Validaciones.LimpiarTexto(nombre, 100),
            CreadoUtc = reloj.AhoraUtc,
        };
        nuevo.HashContrasena = Hasher.HashPassword(nuevo, contrasena);
        db.UsuariosRH.Add(nuevo);
        return (nuevo, null);
    }

    public async Task<(ResultadoInicio Resultado, UsuarioRH? Usuario)> IniciarSesionAsync(string? usuario, string? contrasena)
    {
        var u = NormalizarUsuario(usuario);
        var registro = await db.UsuariosRH.FirstOrDefaultAsync(x => x.Usuario == u);
        var ahora = reloj.AhoraUtc;

        if (registro is null || !registro.Activo)
        {
            Hasher.VerifyHashedPassword(new UsuarioRH(), HashFicticio, contrasena ?? "");
            bitacora.RegistrarAcceso(AccionesBitacora.InicioFallido, null, "Usuario inexistente o inactivo");
            await db.SaveChangesAsync();
            return (ResultadoInicio.Incorrecto, null);
        }

        if (registro.BloqueadoHastaUtc is { } hasta && hasta > ahora)
        {
            bitacora.RegistrarAcceso(AccionesBitacora.InicioFallido, registro, "Intento con cuenta bloqueada");
            await db.SaveChangesAsync();
            return (ResultadoInicio.Bloqueado, null);
        }

        var verificacion = Hasher.VerifyHashedPassword(registro, registro.HashContrasena, contrasena ?? "");
        if (verificacion == PasswordVerificationResult.Failed)
        {
            registro.IntentosFallidos++;
            if (registro.IntentosFallidos >= IntentosAntesDeBloquear)
            {
                registro.IntentosFallidos = 0;
                registro.BloqueadoHastaUtc = ahora.Add(DuracionBloqueo);
                bitacora.RegistrarAcceso(AccionesBitacora.CuentaBloqueada, registro);
                await db.SaveChangesAsync();
                return (ResultadoInicio.Bloqueado, null);
            }
            bitacora.RegistrarAcceso(AccionesBitacora.InicioFallido, registro, "Contraseña incorrecta");
            await db.SaveChangesAsync();
            return (ResultadoInicio.Incorrecto, null);
        }

        if (verificacion == PasswordVerificationResult.SuccessRehashNeeded)
            registro.HashContrasena = Hasher.HashPassword(registro, contrasena!);

        registro.IntentosFallidos = 0;
        registro.BloqueadoHastaUtc = null;
        registro.UltimoAccesoUtc = ahora;
        bitacora.RegistrarAcceso(AccionesBitacora.InicioSesion, registro);
        await db.SaveChangesAsync();
        return (ResultadoInicio.Correcto, registro);
    }

    public bool ContrasenaCorrecta(UsuarioRH usuario, string? contrasena) =>
        Hasher.VerifyHashedPassword(usuario, usuario.HashContrasena, contrasena ?? "") != PasswordVerificationResult.Failed;

    /// <summary>Cambia la contraseña y cierra todas las sesiones abiertas de ese usuario.</summary>
    public void FijarContrasena(UsuarioRH usuario, string contrasena)
    {
        usuario.HashContrasena = Hasher.HashPassword(usuario, contrasena);
        usuario.SelloSeguridad = Guid.NewGuid().ToString("N");
        usuario.IntentosFallidos = 0;
        usuario.BloqueadoHastaUtc = null;
    }
}
