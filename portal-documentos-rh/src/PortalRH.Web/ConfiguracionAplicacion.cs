using System.Threading.RateLimiting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using PortalRH.Web.Configuracion;
using PortalRH.Web.Datos;
using PortalRH.Web.Seguridad;
using PortalRH.Web.Servicios;

namespace PortalRH.Web;

public static class ConfiguracionAplicacion
{
    public static void AgregarPortalRH(this WebApplicationBuilder builder)
    {
        var servicios = builder.Services;
        var configuracion = builder.Configuration;
        var entorno = builder.Environment;

        servicios.AddOptions<OpcionesPortal>()
            .Bind(configuracion.GetSection(OpcionesPortal.Seccion))
            .Validate(o => Uri.TryCreate(o.UrlPublica, UriKind.Absolute, out var u) && (u.Scheme == "https" || entorno.IsDevelopment() || u.IsLoopback),
                "Portal:UrlPublica debe ser una dirección https completa, por ejemplo https://documentos.suempresa.com")
            .Validate(o => o.DiasVigenciaEnlace is >= 1 and <= 60, "Portal:DiasVigenciaEnlace debe estar entre 1 y 60.")
            .Validate(o => o.TamanoMaximoArchivoMB is >= 1 and <= 25, "Portal:TamanoMaximoArchivoMB debe estar entre 1 y 25.")
            .ValidateOnStart();

        var opciones = configuracion.GetSection(OpcionesPortal.Seccion).Get<OpcionesPortal>() ?? new OpcionesPortal();
        // Hasta 5 fotos por envío + margen para el resto del formulario.
        var limiteSolicitud = opciones.TamanoMaximoArchivoBytes * 5 + 1024 * 1024;

        servicios.AddDbContext<PortalDbContext>(o =>
            o.UseSqlServer(configuracion.GetConnectionString("PortalRH"),
                sql => sql.EnableRetryOnFailure(3)));

        var dp = servicios.AddDataProtection().SetApplicationName("PortalDocumentosRH");
        if (!string.IsNullOrWhiteSpace(opciones.CarpetaLlaves))
        {
            dp.PersistKeysToFileSystem(new DirectoryInfo(opciones.CarpetaLlaves));
            if (OperatingSystem.IsWindows())
                dp.ProtectKeysWithDpapi(protectToLocalMachine: true);
        }

        servicios.AddAuthentication(EsquemasSeguridad.RH)
            .AddCookie(EsquemasSeguridad.RH, o =>
            {
                o.Cookie.Name = "portalrh_sesion";
                o.Cookie.HttpOnly = true;
                o.Cookie.SameSite = SameSiteMode.Strict;
                o.Cookie.SecurePolicy = entorno.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
                o.LoginPath = "/rh/entrar";
                o.LogoutPath = "/rh/salir";
                o.AccessDeniedPath = "/rh/entrar";
                o.ReturnUrlParameter = "volver";
                o.ExpireTimeSpan = TimeSpan.FromHours(2);
                o.SlidingExpiration = true;
                o.Events.OnValidatePrincipal = ValidacionSesion.ValidarAsync;
            });
        servicios.AddAuthorization();

        servicios.AddAntiforgery(o =>
        {
            o.Cookie.Name = "portalrh_af";
            o.Cookie.SecurePolicy = entorno.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;
            o.Cookie.SameSite = SameSiteMode.Strict;
        });

        servicios.AddRouting(o => o.LowercaseUrls = true);
        servicios.AddRazorPages(o =>
        {
            o.Conventions.AuthorizeFolder("/Rh");
            o.Conventions.AllowAnonymousToPage("/Rh/Entrar");
        });

        servicios.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
            // Abrir enlaces e iniciar sesión: evita que alguien pruebe miles de combinaciones.
            static OpcionesPortal Leer(HttpContext http) =>
                http.RequestServices.GetRequiredService<Microsoft.Extensions.Options.IOptions<OpcionesPortal>>().Value;
            o.AddPolicy(EsquemasSeguridad.PoliticaAcceso, http => RateLimitPartition.GetFixedWindowLimiter(
                http.Connection.RemoteIpAddress?.ToString() ?? "sin-ip",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = Leer(http).LimiteAccesosPorMinuto, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
            o.AddPolicy(EsquemasSeguridad.PoliticaSubidas, http => RateLimitPartition.GetFixedWindowLimiter(
                http.Connection.RemoteIpAddress?.ToString() ?? "sin-ip",
                _ => new FixedWindowRateLimiterOptions { PermitLimit = Leer(http).LimiteColaboradorPor10Minutos, Window = TimeSpan.FromMinutes(10), QueueLimit = 0 }));
        });

        servicios.Configure<FormOptions>(o =>
        {
            o.MultipartBodyLengthLimit = limiteSolicitud;
            o.ValueCountLimit = 200;
        });
        // El límite general del servidor se deja en su valor normal; solo la página
        // donde el colaborador sube archivos acepta envíos grandes (ver UsarPortalRH).
        servicios.AddSingleton(new LimiteSubidas(limiteSolicitud));
        builder.WebHost.ConfigureKestrel(k => k.AddServerHeader = false);

        if (!entorno.IsDevelopment())
        {
            servicios.AddHsts(o =>
            {
                o.MaxAge = TimeSpan.FromDays(365);
                o.IncludeSubDomains = false;
            });
        }

        servicios.AddHttpContextAccessor();
        servicios.AddSingleton(TimeProvider.System);
        servicios.AddSingleton<Reloj>();
        servicios.AddSingleton<Enlaces>();
        servicios.AddSingleton<ProcesadorArchivos>();
        servicios.AddSingleton<AvisoPrivacidad>();
        servicios.AddScoped<Bitacora>();
        servicios.AddScoped<Expedientes>();
        servicios.AddScoped<UsuariosRH>();
        servicios.AddScoped<AccesoColaborador>();
    }

    public static void UsarPortalRH(this WebApplication app)
    {
        var portal = app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<OpcionesPortal>>().Value;
        if (portal.AvisoPrivacidad.Version.Equals("PENDIENTE", StringComparison.OrdinalIgnoreCase))
            app.Logger.LogWarning("El aviso de privacidad sigue siendo el texto de ejemplo. Reemplázalo antes de usar el portal con datos reales.");

        if (!app.Environment.IsDevelopment())
        {
            app.UseExceptionHandler("/error");
            app.UseHsts();
            app.UseHttpsRedirection();
        }
        app.UseStatusCodePagesWithReExecute("/error", "?codigo={0}");

        var limite = app.Services.GetRequiredService<LimiteSubidas>().Bytes;
        app.Use((http, siguiente) =>
        {
            // Funciona igual en IIS y en Kestrel.
            if (HttpMethods.IsPost(http.Request.Method)
                && http.Request.Path.StartsWithSegments("/colaborador", StringComparison.OrdinalIgnoreCase)
                && http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } f)
                f.MaxRequestBodySize = limite;
            return siguiente(http);
        });

        app.UseMiddleware<EncabezadosSeguridad>();
        app.UseMiddleware<RestriccionRedPanel>();
        app.UseStaticFiles();
        app.UseRouting();
        app.UseRateLimiter();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapRazorPages();
    }
}

public sealed record LimiteSubidas(long Bytes);
