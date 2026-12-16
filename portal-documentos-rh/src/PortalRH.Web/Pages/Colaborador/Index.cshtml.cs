using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.Extensions.Options;
using PortalRH.Web.Configuracion;
using PortalRH.Web.Datos;
using PortalRH.Web.Seguridad;
using PortalRH.Web.Servicios;

namespace PortalRH.Web.Pages.Colaborador;

public class FormularioDatos
{
    public string? Nombres { get; set; }
    public string? ApellidoPaterno { get; set; }
    public string? ApellidoMaterno { get; set; }
    public string? Curp { get; set; }
    public string? Rfc { get; set; }
    public string? Nss { get; set; }
}

// Límite por dirección IP para todo lo que hace el colaborador (ver, guardar, subir).
[EnableRateLimiting(EsquemasSeguridad.PoliticaSubidas)]
public class IndexModel(
    AccesoColaborador acceso,
    Expedientes expedientes,
    ProcesadorArchivos procesador,
    AvisoPrivacidad aviso,
    IOptions<OpcionesPortal> opciones,
    ILogger<IndexModel> log) : PageModel
{
    public Candidato? Candidato { get; private set; }
    public AvisoPrivacidad Aviso => aviso;
    public OpcionesPortal Opciones => opciones.Value;

    [BindProperty]
    public FormularioDatos Datos { get; set; } = new();

    /// <summary>Errores de subida por tipo de documento (se muestran junto a su tarjeta).</summary>
    public Dictionary<TipoDocumento, string> ErroresSubida { get; } = [];

    public bool MostrarDatosAbiertos { get; private set; }

    public async Task<IActionResult> OnGetAsync()
    {
        Candidato = await acceso.ObtenerAsync(HttpContext);
        if (Candidato is null)
            return SinAcceso();
        LlenarFormulario();
        return Page();
    }

    public async Task<IActionResult> OnPostAceptarAvisoAsync(bool acepto)
    {
        Candidato = await acceso.ObtenerAsync(HttpContext);
        if (Candidato is null)
            return SinAcceso();
        if (!acepto)
        {
            ModelState.AddModelError("acepto", "Para continuar marca la casilla de aceptación.");
            return Page();
        }
        await expedientes.AceptarAvisoAsync(Candidato);
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostDatosAsync()
    {
        Candidato = await acceso.ObtenerAsync(HttpContext);
        if (Candidato is null)
            return SinAcceso();
        if (Candidato.AvisoAceptadoUtc is null)
            return RedirectToPage();

        ModelState.Clear();
        var datos = new DatosPersonales(Datos.Nombres ?? "", Datos.ApellidoPaterno ?? "", Datos.ApellidoMaterno,
            Datos.Curp ?? "", Datos.Rfc ?? "", Datos.Nss ?? "");
        var errores = Expedientes.ValidarDatos(datos);
        if (errores.Count > 0)
        {
            foreach (var (campo, error) in errores)
                ModelState.AddModelError($"{nameof(Datos)}.{campo}", error);
            MostrarDatosAbiertos = true;
            return Page();
        }
        await expedientes.GuardarDatosAsync(Candidato, datos);
        TempData["Exito"] = "Tus datos se guardaron.";
        return RedirectToPage();
    }

    public async Task<IActionResult> OnPostSubirAsync(TipoDocumento tipo, List<IFormFile>? archivos)
    {
        Candidato = await acceso.ObtenerAsync(HttpContext);
        if (Candidato is null)
            return SinAcceso();
        if (Candidato.AvisoAceptadoUtc is null || !Enum.IsDefined(tipo))
            return RedirectToPage();

        LlenarFormulario();
        if (!Expedientes.PuedeSubir(Candidato, tipo))
        {
            ErroresSubida[tipo] = "Este documento ya fue aprobado; no es necesario volver a subirlo.";
            return Page();
        }

        archivos ??= [];
        if (archivos.Count == 0)
        {
            ErroresSubida[tipo] = "Elige un archivo para subir.";
            return Page();
        }
        if (archivos.Count > ProcesadorArchivos.MaximoFotos(TipoDocumento.Cv))
        {
            ErroresSubida[tipo] = "Elegiste demasiados archivos.";
            return Page();
        }

        var recibidos = new List<ArchivoRecibido>();
        foreach (var archivo in archivos)
        {
            if (archivo.Length > opciones.Value.TamanoMaximoArchivoBytes)
            {
                ErroresSubida[tipo] = $"Cada archivo puede pesar como máximo {opciones.Value.TamanoMaximoArchivoMB} MB.";
                return Page();
            }
            using var memoria = new MemoryStream((int)archivo.Length);
            await archivo.CopyToAsync(memoria);
            recibidos.Add(new ArchivoRecibido(archivo.FileName, memoria.ToArray()));
        }

        ResultadoArchivo resultado;
        try
        {
            resultado = procesador.Procesar(tipo, recibidos);
        }
        catch (Exception e)
        {
            // No se registra el contenido ni el nombre del archivo, solo el error técnico.
            log.LogError(e, "Error al procesar un archivo del candidato {Id}", Candidato.Id);
            resultado = ResultadoArchivo.Falla("No se pudo procesar el archivo. Intenta con otro o súbelo como PDF.");
        }

        if (!resultado.Exito)
        {
            ErroresSubida[tipo] = resultado.Error!;
            return Page();
        }

        await expedientes.GuardarDocumentoAsync(Candidato, tipo, resultado.Archivo!);
        TempData["Exito"] = $"Recibimos tu documento: {Textos.Nombre(tipo)}. Recursos Humanos lo revisará.";
        return RedirectToPage(null, null, null, $"doc-{(int)tipo}");
    }

    private void LlenarFormulario()
    {
        if (Candidato is null) return;
        Datos = new FormularioDatos
        {
            Nombres = Candidato.Nombres,
            ApellidoPaterno = Candidato.ApellidoPaterno,
            ApellidoMaterno = Candidato.ApellidoMaterno,
            Curp = Candidato.Curp,
            Rfc = Candidato.Rfc,
            Nss = Candidato.Nss,
        };
        MostrarDatosAbiertos = Candidato.DatosCapturadosUtc is null;
    }

    private IActionResult SinAcceso()
    {
        acceso.Cerrar(HttpContext);
        return RedirectToPage("/Acceso");
    }

    public Documento? DocumentoDe(TipoDocumento tipo) => Candidato?.Documentos.FirstOrDefault(d => d.Tipo == tipo);

    public int Aprobados => Candidato?.Documentos.Count(d => d.Estado == EstadoDocumento.Aprobado) ?? 0;
    public int Recibidos => Candidato?.Documentos.Count ?? 0;
}
