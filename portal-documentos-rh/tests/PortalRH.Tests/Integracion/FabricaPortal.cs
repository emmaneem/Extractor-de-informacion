using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;
using PortalRH.Web.Datos;
using PortalRH.Web.Servicios;

namespace PortalRH.Tests.Integracion;

/// <summary>
/// Las pruebas de integración necesitan un SQL Server. Se activan con la variable
/// de entorno PORTALRH_PRUEBAS_SQL (cadena de conexión SIN base de datos);
/// cada prueba crea su propia base temporal y la borra al terminar.
/// </summary>
public sealed class FactSqlAttribute : FactAttribute
{
    public const string Variable = "PORTALRH_PRUEBAS_SQL";

    public FactSqlAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable(Variable)))
            Skip = $"Define {Variable} para ejecutar las pruebas con SQL Server.";
    }
}

public sealed class FabricaPortal : WebApplicationFactory<Program>
{
    public FakeTimeProvider Tiempo { get; } = new(new DateTimeOffset(2026, 12, 1, 16, 0, 0, TimeSpan.Zero));
    private readonly string _cadena;
    private readonly Dictionary<string, string?> _ajustes;

    public FabricaPortal(Dictionary<string, string?>? ajustes = null)
    {
        var b = new SqlConnectionStringBuilder(Environment.GetEnvironmentVariable(FactSqlAttribute.Variable))
        {
            InitialCatalog = "PortalRH_Prueba_" + Guid.NewGuid().ToString("N")[..10],
        };
        _cadena = b.ConnectionString;
        _ajustes = ajustes ?? [];
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:PortalRH", _cadena);
        builder.UseSetting("Portal:UrlPublica", "http://localhost");
        builder.UseSetting("Portal:NombreEmpresa", "Empresa de prueba");
        builder.UseSetting("Portal:LimiteAccesosPorMinuto", "1000");
        builder.UseSetting("Portal:LimiteColaboradorPor10Minutos", "1000");
        foreach (var (clave, valor) in _ajustes)
            builder.UseSetting(clave, valor);
        builder.ConfigureTestServices(s =>
        {
            s.AddSingleton<TimeProvider>(Tiempo);
        });
    }

    public async Task PrepararAsync()
    {
        using var alcance = Services.CreateScope();
        await alcance.ServiceProvider.GetRequiredService<PortalDbContext>().Database.MigrateAsync();
    }

    public override async ValueTask DisposeAsync()
    {
        try
        {
            using var alcance = Services.CreateScope();
            await alcance.ServiceProvider.GetRequiredService<PortalDbContext>().Database.EnsureDeletedAsync();
        }
        catch { /* si el servidor no está disponible, no hay nada que borrar */ }
        await base.DisposeAsync();
    }

    public async Task<T> ConBdAsync<T>(Func<PortalDbContext, IServiceProvider, Task<T>> accion)
    {
        using var alcance = Services.CreateScope();
        return await accion(alcance.ServiceProvider.GetRequiredService<PortalDbContext>(), alcance.ServiceProvider);
    }

    public async Task CrearUsuarioAsync(string usuario, string contrasena)
    {
        await ConBdAsync(async (db, sp) =>
        {
            var (u, error) = await sp.GetRequiredService<UsuariosRH>().CrearAsync(usuario, "Usuario " + usuario, contrasena);
            Assert.Null(error);
            await db.SaveChangesAsync();
            return u!;
        });
    }

    public HttpClient Cliente() => CreateClient(new WebApplicationFactoryClientOptions
    {
        AllowAutoRedirect = false,
        HandleCookies = true,
        BaseAddress = new Uri("http://localhost"),
    });
}

/// <summary>Ayudas para navegar como lo haría un navegador.</summary>
public static partial class Navegador
{
    [GeneratedRegex("name=\"__RequestVerificationToken\" type=\"hidden\" value=\"([^\"]+)\"")]
    private static partial Regex PatronToken();

    public static async Task<string> TokenFormularioAsync(this HttpClient c, string url)
    {
        var html = await c.GetStringAsync(url);
        return PatronToken().Match(html).Groups[1].Value;
    }

    public static async Task<HttpResponseMessage> EnviarAsync(this HttpClient c, string paginaConFormulario, string destino, Dictionary<string, string> campos)
    {
        var token = await c.TokenFormularioAsync(paginaConFormulario);
        campos["__RequestVerificationToken"] = token;
        return await c.PostAsync(destino, new FormUrlEncodedContent(campos));
    }

    public static async Task EntrarAsync(this HttpClient c, string usuario, string contrasena)
    {
        var r = await c.EnviarAsync("/rh/entrar", "/rh/entrar", new() { ["Usuario"] = usuario, ["Contrasena"] = contrasena });
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal("/rh", r.Headers.Location?.OriginalString);
    }

    public static string Destino(this HttpResponseMessage r) => r.Headers.Location?.OriginalString ?? "";
}
