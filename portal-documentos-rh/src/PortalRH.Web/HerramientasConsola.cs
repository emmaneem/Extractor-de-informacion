using System.Text;
using Microsoft.EntityFrameworkCore;
using PortalRH.Web.Datos;
using PortalRH.Web.Servicios;

namespace PortalRH.Web;

/// <summary>
/// Comandos para el área de sistemas, ejecutados desde la consola del servidor:
///   PortalRH.Web.exe crear-usuario
///   PortalRH.Web.exe aplicar-migraciones
/// </summary>
public static class HerramientasConsola
{
    private static readonly string[] Comandos = ["crear-usuario", "aplicar-migraciones", "ayuda"];

    public static bool EsComando(string[] args) => args.Length > 0 && Comandos.Contains(args[0]);

    public static async Task<int> EjecutarAsync(IServiceProvider servicios, string[] args)
    {
        using var alcance = servicios.CreateScope();
        var db = alcance.ServiceProvider.GetRequiredService<PortalDbContext>();
        switch (args[0])
        {
            case "aplicar-migraciones":
                Console.WriteLine("Aplicando cambios a la base de datos...");
                await db.Database.MigrateAsync();
                Console.WriteLine("Listo.");
                return 0;

            case "crear-usuario":
                return await CrearUsuarioAsync(alcance.ServiceProvider, db);

            default:
                Console.WriteLine("Comandos disponibles:");
                Console.WriteLine("  crear-usuario         Crea un usuario del panel de RH.");
                Console.WriteLine("  aplicar-migraciones   Crea o actualiza las tablas en SQL Server.");
                return 0;
        }
    }

    private static async Task<int> CrearUsuarioAsync(IServiceProvider servicios, PortalDbContext db)
    {
        var usuarios = servicios.GetRequiredService<UsuariosRH>();

        Console.Write("Usuario (ej. maria.lopez): ");
        var usuario = Console.ReadLine();
        if (UsuariosRH.ErrorUsuario(usuario) is { } errorUsuario) { Console.Error.WriteLine(errorUsuario); return 1; }

        Console.Write("Nombre para mostrar: ");
        var nombre = Console.ReadLine();
        if (string.IsNullOrWhiteSpace(nombre)) { Console.Error.WriteLine("Escribe un nombre."); return 1; }

        var contrasena = LeerOculto($"Contraseña (mínimo {UsuariosRH.LongitudMinima} caracteres): ");
        var confirmacion = LeerOculto("Repite la contraseña: ");
        if (UsuariosRH.ErrorContrasena(contrasena, confirmacion) is { } errorContrasena) { Console.Error.WriteLine(errorContrasena); return 1; }

        var (nuevo, error) = await usuarios.CrearAsync(usuario!, nombre, contrasena);
        if (error is not null) { Console.Error.WriteLine(error); return 1; }
        db.Bitacora.Add(new RegistroBitacora
        {
            FechaUtc = DateTime.UtcNow,
            Accion = AccionesBitacora.UsuarioCreado,
            UsuarioRH = "consola",
            Detalle = $"Usuario: {nuevo!.Usuario}",
        });
        await db.SaveChangesAsync();
        Console.WriteLine($"Usuario \"{nuevo.Usuario}\" creado.");
        return 0;
    }

    private static string LeerOculto(string mensaje)
    {
        Console.Write(mensaje);
        if (Console.IsInputRedirected)
            return Console.ReadLine() ?? "";
        var sb = new StringBuilder();
        while (true)
        {
            var tecla = Console.ReadKey(intercept: true);
            if (tecla.Key == ConsoleKey.Enter) break;
            if (tecla.Key == ConsoleKey.Backspace) { if (sb.Length > 0) sb.Length--; continue; }
            if (!char.IsControl(tecla.KeyChar)) sb.Append(tecla.KeyChar);
        }
        Console.WriteLine();
        return sb.ToString();
    }
}
