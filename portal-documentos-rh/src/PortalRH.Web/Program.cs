using PortalRH.Web;

var esComando = HerramientasConsola.EsComando(args);

var builder = WebApplication.CreateBuilder(esComando ? [] : args);
builder.AgregarPortalRH();
var app = builder.Build();

if (esComando)
    return await HerramientasConsola.EjecutarAsync(app.Services, args);

app.UsarPortalRH();
await app.RunAsync();
return 0;

/// <summary>Visible para las pruebas automáticas.</summary>
public partial class Program;
