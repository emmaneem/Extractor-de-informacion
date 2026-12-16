using System.Net;
using System.Net.Http.Headers;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PortalRH.Web.Datos;
using PortalRH.Web.Servicios;

namespace PortalRH.Tests.Integracion;

// Datos ficticios. Cada prueba usa una base de datos temporal propia.
public partial class PortalTests
{
    private const string Contrasena = "Frase-de-prueba-larga-2026";

    private static async Task<FabricaPortal> NuevaAsync(Dictionary<string, string?>? ajustes = null)
    {
        var f = new FabricaPortal(ajustes);
        await f.PrepararAsync();
        await f.CrearUsuarioAsync("rh.uno", Contrasena);
        return f;
    }

    private static Task<(int Id, string Token)> CrearCandidatoAsync(FabricaPortal f, string nombre = "Ana Prueba Ficticia") =>
        f.ConBdAsync(async (_, sp) =>
        {
            var (c, token) = await sp.GetRequiredService<Expedientes>().CrearAsync(nombre, "525512345678", "ana@example.com", "Recepción", null);
            return (c.Id, token);
        });

    /// <summary>Abre el enlace como lo haría el colaborador; devuelve su cliente con la cookie de acceso.</summary>
    private static async Task<HttpClient> AbrirEnlaceAsync(FabricaPortal f, string token)
    {
        var cel = f.Cliente();
        var r = await cel.GetAsync($"/c/{token}");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.Equal("/colaborador", r.Destino());
        return cel;
    }

    private static async Task<HttpResponseMessage> SubirAsync(HttpClient cel, TipoDocumento tipo, params (byte[] Datos, string Nombre)[] archivos)
    {
        var token = await cel.TokenFormularioAsync("/colaborador");
        using var contenido = new MultipartFormDataContent
        {
            { new StringContent(token), "__RequestVerificationToken" },
            { new StringContent(tipo.ToString()), "tipo" },
        };
        foreach (var (datos, nombre) in archivos)
        {
            var parte = new ByteArrayContent(datos);
            parte.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
            contenido.Add(parte, "archivos", nombre);
        }
        return await cel.PostAsync("/colaborador?handler=Subir", contenido);
    }

    [GeneratedRegex(@"http://localhost/c/([A-Za-z0-9_-]{43})")]
    private static partial Regex PatronEnlace();

    // ------------------------------------------------------------------

    [FactSql]
    public async Task FlujoCompletoDesdeElAltaHastaElExpedienteCompleto()
    {
        await using var f = await NuevaAsync();
        var rh = f.Cliente();
        await rh.EntrarAsync("rh.uno", Contrasena);

        // Alta
        var alta = await rh.EnviarAsync("/rh/nuevo", "/rh/nuevo", new()
        {
            ["NombreCompleto"] = "Ana Prueba Ficticia",
            ["WhatsApp"] = "55 1234 5678",
            ["Correo"] = "ana@example.com",
            ["Vacante"] = "Recepción",
        });
        Assert.Equal(HttpStatusCode.Redirect, alta.StatusCode);
        var paginaEnlace = await rh.GetStringAsync(alta.Destino());
        var token = PatronEnlace().Match(paginaEnlace).Groups[1].Value;
        Assert.Equal(43, token.Length);
        Assert.DoesNotContain(token, await rh.GetStringAsync(alta.Destino())); // solo se muestra una vez

        // En la base solo está la huella del token, no el token
        var id = int.Parse(alta.Destino().Split('/').Last());
        var huella = await f.ConBdAsync((db, _) => db.Candidatos.Where(c => c.Id == id).Select(c => c.TokenHash).FirstAsync());
        Assert.Equal(Enlaces.Huella(token), huella);

        // Colaborador: aviso, datos y documentos
        var cel = await AbrirEnlaceAsync(f, token);
        Assert.Contains("aviso de privacidad", await cel.GetStringAsync("/colaborador"));
        var acepta = await cel.EnviarAsync("/colaborador", "/colaborador?handler=AceptarAviso", new() { ["acepto"] = "true" });
        Assert.Equal(HttpStatusCode.Redirect, acepta.StatusCode);

        var datos = await cel.EnviarAsync("/colaborador", "/colaborador?handler=Datos", new()
        {
            ["Datos.Nombres"] = "Ana",
            ["Datos.ApellidoPaterno"] = "Prueba",
            ["Datos.Curp"] = "PEPJ900101HDFRRN09",
            ["Datos.Rfc"] = "PEPJ900101AB1",
            ["Datos.Nss"] = "12345678903",
        });
        Assert.Equal(HttpStatusCode.Redirect, datos.StatusCode);

        var pdf = ProcesadorArchivosTests.PdfSimple();
        foreach (var tipo in Textos.DocumentosRequeridos)
        {
            var r = tipo == TipoDocumento.Ine
                ? await SubirAsync(cel, tipo, (ProcesadorArchivosTests.Foto(1200, 800), "frente.jpg"), (ProcesadorArchivosTests.Foto(1200, 800), "reverso.jpg"))
                : await SubirAsync(cel, tipo, (pdf, "doc.pdf"));
            Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        }

        // RH aprueba todo → expediente completo y enlace cerrado
        var docs = await f.ConBdAsync((db, _) => db.Documentos.Where(d => d.CandidatoId == id).Select(d => d.Id).ToListAsync());
        Assert.Equal(6, docs.Count);
        foreach (var docId in docs)
        {
            var r = await rh.EnviarAsync($"/rh/candidato/{id}", $"/rh/candidato/{id}?handler=Aprobar", new() { ["documentoId"] = docId.ToString() });
            Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        }
        var activo = await f.ConBdAsync((db, _) => db.Candidatos.Where(c => c.Id == id).Select(c => c.EnlaceActivo).FirstAsync());
        Assert.False(activo);
        Assert.Equal("/c", (await cel.GetAsync("/colaborador")).Destino());

        // Descargas
        var zip = await rh.GetAsync($"/rh/candidato/{id}?handler=Zip");
        Assert.Equal("application/zip", zip.Content.Headers.ContentType?.MediaType);
        var ver = await rh.GetAsync($"/rh/candidato/{id}?handler=Archivo&documentoId={docs[0]}");
        Assert.Equal("application/pdf", ver.Content.Headers.ContentType?.MediaType);
        Assert.Equal("inline", ver.Content.Headers.ContentDisposition?.DispositionType);
    }

    [FactSql]
    public async Task ElEnlaceVenceALos7DiasYRhPuedeExtenderlo()
    {
        await using var f = await NuevaAsync();
        var (id, token) = await CrearCandidatoAsync(f);

        f.Tiempo.Advance(TimeSpan.FromDays(6.9));
        await AbrirEnlaceAsync(f, token); // todavía funciona

        f.Tiempo.Advance(TimeSpan.FromDays(0.2));
        Assert.Equal(HttpStatusCode.NotFound, (await f.Cliente().GetAsync($"/c/{token}")).StatusCode);

        var rh = f.Cliente();
        await rh.EntrarAsync("rh.uno", Contrasena);
        await rh.EnviarAsync($"/rh/candidato/{id}", $"/rh/candidato/{id}?handler=Extender", []);
        await AbrirEnlaceAsync(f, token); // el mismo enlace vuelve a funcionar
    }

    [FactSql]
    public async Task GenerarUnEnlaceNuevoInvalidaElAnterior()
    {
        await using var f = await NuevaAsync();
        var (id, viejo) = await CrearCandidatoAsync(f);
        var cel = await AbrirEnlaceAsync(f, viejo);

        var rh = f.Cliente();
        await rh.EntrarAsync("rh.uno", Contrasena);
        var r = await rh.EnviarAsync($"/rh/candidato/{id}", $"/rh/candidato/{id}?handler=Regenerar", []);
        var nuevo = PatronEnlace().Match(await rh.GetStringAsync(r.Destino())).Groups[1].Value;

        Assert.NotEqual(viejo, nuevo);
        Assert.Equal(HttpStatusCode.NotFound, (await f.Cliente().GetAsync($"/c/{viejo}")).StatusCode);
        Assert.Equal("/c", (await cel.GetAsync("/colaborador")).Destino()); // la sesión con el enlace viejo también se corta
        await AbrirEnlaceAsync(f, nuevo);
    }

    [FactSql]
    public async Task NoContratadoBorraTodoYSoloDejaUnRegistroSinDatosPersonales()
    {
        await using var f = await NuevaAsync();
        var (id, token) = await CrearCandidatoAsync(f, "Nombre Que Debe Desaparecer");
        var cel = await AbrirEnlaceAsync(f, token);
        await cel.EnviarAsync("/colaborador", "/colaborador?handler=AceptarAviso", new() { ["acepto"] = "true" });
        await SubirAsync(cel, TipoDocumento.Cv, (ProcesadorArchivosTests.Docx(), "cv.docx"));

        var rh = f.Cliente();
        await rh.EntrarAsync("rh.uno", Contrasena);

        // Sin la casilla de confirmación no se borra
        await rh.EnviarAsync($"/rh/candidato/{id}", $"/rh/candidato/{id}?handler=NoContratado", []);
        Assert.Equal(1, await f.ConBdAsync((db, _) => db.Candidatos.CountAsync()));

        var r = await rh.EnviarAsync($"/rh/candidato/{id}", $"/rh/candidato/{id}?handler=NoContratado", new() { ["confirmar"] = "true" });
        Assert.Equal("/rh", r.Destino());

        await f.ConBdAsync(async (db, _) =>
        {
            Assert.Equal(0, await db.Candidatos.CountAsync());
            Assert.Equal(0, await db.Documentos.CountAsync());
            Assert.Equal(0, await db.DocumentosContenido.CountAsync());
            var registros = await db.Bitacora.ToListAsync();
            Assert.Contains(registros, b => b.Accion == AccionesBitacora.NoContratadoEliminado && b.CandidatoId == id && b.UsuarioRH == "rh.uno");
            Assert.DoesNotContain(registros, b => (b.Detalle ?? "").Contains("Desaparecer"));
            return 0;
        });
        Assert.Equal("/c", (await cel.GetAsync("/colaborador")).Destino());
        Assert.Equal(HttpStatusCode.NotFound, (await rh.GetAsync($"/rh/candidato/{id}")).StatusCode);
    }

    [FactSql]
    public async Task UnDocumentoAprobadoNoSePuedeReemplazar()
    {
        await using var f = await NuevaAsync();
        var (id, token) = await CrearCandidatoAsync(f);
        var cel = await AbrirEnlaceAsync(f, token);
        await cel.EnviarAsync("/colaborador", "/colaborador?handler=AceptarAviso", new() { ["acepto"] = "true" });
        await SubirAsync(cel, TipoDocumento.Curp, (ProcesadorArchivosTests.PdfSimple(), "curp.pdf"));

        var rh = f.Cliente();
        await rh.EntrarAsync("rh.uno", Contrasena);
        var docId = await f.ConBdAsync((db, _) => db.Documentos.Select(d => d.Id).FirstAsync());
        await rh.EnviarAsync($"/rh/candidato/{id}", $"/rh/candidato/{id}?handler=Aprobar", new() { ["documentoId"] = docId.ToString() });

        var r = await SubirAsync(cel, TipoDocumento.Curp, (ProcesadorArchivosTests.PdfSimple("% otro\n"), "otro.pdf"));
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        Assert.Contains("ya fue aprobado", await r.Content.ReadAsStringAsync());
        var nombre = await f.ConBdAsync((db, _) => db.Documentos.Select(d => d.NombreOriginal).FirstAsync());
        Assert.Equal("curp.pdf", nombre);
    }

    [FactSql]
    public async Task ReemplazarUnDocumentoNoDejaDosVersiones()
    {
        await using var f = await NuevaAsync();
        var (_, token) = await CrearCandidatoAsync(f);
        var cel = await AbrirEnlaceAsync(f, token);
        await cel.EnviarAsync("/colaborador", "/colaborador?handler=AceptarAviso", new() { ["acepto"] = "true" });
        await SubirAsync(cel, TipoDocumento.Rfc, (ProcesadorArchivosTests.PdfSimple(), "uno.pdf"));
        await SubirAsync(cel, TipoDocumento.Rfc, (ProcesadorArchivosTests.PdfSimple("% dos\n"), "dos.pdf"));
        await f.ConBdAsync(async (db, _) =>
        {
            Assert.Equal(1, await db.Documentos.CountAsync());
            Assert.Equal(1, await db.DocumentosContenido.CountAsync());
            Assert.Equal("dos.pdf", (await db.Documentos.FirstAsync()).NombreOriginal);
            return 0;
        });
    }

    [FactSql]
    public async Task SinAceptarElAvisoNoSePuedeSubirNada()
    {
        await using var f = await NuevaAsync();
        var (_, token) = await CrearCandidatoAsync(f);
        var cel = await AbrirEnlaceAsync(f, token);
        await SubirAsync(cel, TipoDocumento.Cv, (ProcesadorArchivosTests.Docx(), "cv.docx"));
        Assert.Equal(0, await f.ConBdAsync((db, _) => db.Documentos.CountAsync()));
    }

    [FactSql]
    public async Task CincoIntentosFallidosBloqueanLaCuenta()
    {
        await using var f = await NuevaAsync();
        var c = f.Cliente();
        for (var i = 0; i < 5; i++)
            await c.EnviarAsync("/rh/entrar", "/rh/entrar", new() { ["Usuario"] = "rh.uno", ["Contrasena"] = "equivocada-" + i });

        var r = await c.EnviarAsync("/rh/entrar", "/rh/entrar", new() { ["Usuario"] = "rh.uno", ["Contrasena"] = Contrasena });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode); // no entra, aunque la contraseña sea correcta
        Assert.Contains("bloqueada", await r.Content.ReadAsStringAsync());

        f.Tiempo.Advance(TimeSpan.FromMinutes(16));
        await c.EntrarAsync("rh.uno", Contrasena);
    }

    [FactSql]
    public async Task DesactivarUnUsuarioCierraSuSesion()
    {
        await using var f = await NuevaAsync();
        await f.CrearUsuarioAsync("rh.dos", Contrasena);
        var uno = f.Cliente();
        var dos = f.Cliente();
        await uno.EntrarAsync("rh.uno", Contrasena);
        await dos.EntrarAsync("rh.dos", Contrasena);
        Assert.Equal(HttpStatusCode.OK, (await dos.GetAsync("/rh")).StatusCode);

        var idDos = await f.ConBdAsync((db, _) => db.UsuariosRH.Where(u => u.Usuario == "rh.dos").Select(u => u.Id).FirstAsync());
        await uno.EnviarAsync("/rh/usuarios", "/rh/usuarios?handler=Activo", new() { ["usuarioId"] = idDos.ToString(), ["activo"] = "false" });

        var r = await dos.GetAsync("/rh");
        Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
        Assert.StartsWith("http://localhost/rh/entrar", r.Destino());
    }

    [FactSql]
    public async Task ElPanelYLosArchivosRequierenSesion()
    {
        await using var f = await NuevaAsync();
        var (id, token) = await CrearCandidatoAsync(f);
        var anonimo = f.Cliente();
        foreach (var url in new[] { "/rh", $"/rh/candidato/{id}", $"/rh/candidato/{id}?handler=Zip", $"/rh/candidato/{id}?handler=Archivo&documentoId=1", "/rh/usuarios", "/rh/bitacora" })
        {
            var r = await anonimo.GetAsync(url);
            Assert.Equal(HttpStatusCode.Redirect, r.StatusCode);
            Assert.Contains("/rh/entrar", r.Destino());
        }

        // Tener el enlace del colaborador no da acceso al panel
        var cel = await AbrirEnlaceAsync(f, token);
        Assert.Equal(HttpStatusCode.Redirect, (await cel.GetAsync($"/rh/candidato/{id}")).StatusCode);
    }

    [FactSql]
    public async Task LosFormulariosRechazanEnviosSinTokenAntifalsificacion()
    {
        await using var f = await NuevaAsync();
        var (id, _) = await CrearCandidatoAsync(f);
        var rh = f.Cliente();
        await rh.EntrarAsync("rh.uno", Contrasena);
        var r = await rh.PostAsync($"/rh/candidato/{id}?handler=NoContratado",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["confirmar"] = "true" }));
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
        Assert.Equal(1, await f.ConBdAsync((db, _) => db.Candidatos.CountAsync()));
    }

    [FactSql]
    public async Task EncabezadosDeSeguridad()
    {
        await using var f = await NuevaAsync();
        var r = await f.Cliente().GetAsync("/rh/entrar");
        Assert.Equal("no-referrer", r.Headers.GetValues("Referrer-Policy").Single());
        Assert.Equal("DENY", r.Headers.GetValues("X-Frame-Options").Single());
        Assert.Contains("frame-ancestors 'none'", r.Headers.GetValues("Content-Security-Policy").Single());
        Assert.True(r.Headers.CacheControl?.NoStore);
    }

    [FactSql]
    public async Task ElPanelPuedeLimitarseALaRedDeLaOficina()
    {
        await using var f = await NuevaAsync(new() { ["Portal:RedesPermitidasPanelRH:0"] = "192.168.50.0/24" });
        // El servidor de pruebas no tiene IP de origen: queda fuera de la red permitida.
        Assert.Equal(HttpStatusCode.NotFound, (await f.Cliente().GetAsync("/rh/entrar")).StatusCode);
        // La parte del colaborador sigue disponible desde internet.
        var (_, token) = await CrearCandidatoAsync(f);
        await AbrirEnlaceAsync(f, token);
    }

    [FactSql]
    public async Task DemasiadosIntentosDeAbrirEnlacesSeFrenan()
    {
        await using var f = await NuevaAsync(new() { ["Portal:LimiteAccesosPorMinuto"] = "3" });
        var c = f.Cliente();
        for (var i = 0; i < 3; i++)
            Assert.Equal(HttpStatusCode.NotFound, (await c.GetAsync("/c/" + new string('x', 43))).StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, (await c.GetAsync("/c/" + new string('y', 43))).StatusCode);
    }
}
