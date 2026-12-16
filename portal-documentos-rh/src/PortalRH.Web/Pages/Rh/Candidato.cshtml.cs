using System.IO.Compression;
using System.Net.Mime;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using PortalRH.Web.Datos;
using PortalRH.Web.Seguridad;
using PortalRH.Web.Servicios;

namespace PortalRH.Web.Pages.Rh;

public class CandidatoModel(PortalDbContext db, Expedientes expedientes, Bitacora bitacora, Reloj reloj) : PageModel
{
    public Candidato Candidato { get; private set; } = null!;
    public List<string> Observaciones { get; private set; } = [];
    public Dictionary<int, string> NombresRevisores { get; private set; } = [];

    private async Task<Candidato?> CargarAsync(int id) =>
        await db.Candidatos.Include(c => c.Documentos).FirstOrDefaultAsync(c => c.Id == id);

    public async Task<IActionResult> OnGetAsync(int id)
    {
        var c = await CargarAsync(id);
        if (c is null)
            return NotFound();
        Candidato = c;
        Observaciones = Validaciones.Observaciones(c.Curp, c.Rfc, c.Nss);
        var ids = c.Documentos.Where(d => d.RevisadoPorId != null).Select(d => d.RevisadoPorId!.Value).Distinct().ToList();
        NombresRevisores = await db.UsuariosRH.AsNoTracking().Where(u => ids.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Nombre);
        return Page();
    }

    // ---------- Archivos ----------

    public async Task<IActionResult> OnGetArchivoAsync(int id, int documentoId, bool descargar)
    {
        var doc = await db.Documentos.AsNoTracking().FirstOrDefaultAsync(d => d.Id == documentoId && d.CandidatoId == id);
        if (doc is null)
            return NotFound();
        var datos = await db.DocumentosContenido.AsNoTracking()
            .Where(x => x.DocumentoId == doc.Id).Select(x => x.Datos).FirstOrDefaultAsync();
        if (datos is null)
            return NotFound();

        var esPdf = doc.TipoContenido == ProcesadorArchivos.TipoPdf;
        var enLinea = esPdf && !descargar;
        bitacora.RegistrarRH(enLinea ? AccionesBitacora.DocumentoVisto : AccionesBitacora.DocumentoDescargado, id, Textos.NombreArchivo(doc.Tipo));
        await db.SaveChangesAsync();

        var nombre = $"{Textos.NombreArchivo(doc.Tipo)}_{id}{doc.Extension}";
        if (enLinea)
        {
            Response.Headers.ContentDisposition = new ContentDisposition { Inline = true, FileName = nombre }.ToString();
            return File(datos, doc.TipoContenido);
        }
        return File(datos, doc.TipoContenido, nombre);
    }

    public async Task<IActionResult> OnGetZipAsync(int id)
    {
        var c = await db.Candidatos.AsNoTracking().Include(x => x.Documentos).FirstOrDefaultAsync(x => x.Id == id);
        if (c is null)
            return NotFound();
        if (c.Documentos.Count == 0)
        {
            TempData["Error"] = "Este candidato todavía no tiene documentos.";
            return Redirect($"/rh/candidato/{id}");
        }

        using var memoria = new MemoryStream();
        using (var zip = new ZipArchive(memoria, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var doc in c.Documentos.OrderBy(d => d.Tipo))
            {
                var datos = await db.DocumentosContenido.AsNoTracking()
                    .Where(x => x.DocumentoId == doc.Id).Select(x => x.Datos).FirstAsync();
                var entrada = zip.CreateEntry($"{(int)doc.Tipo:00}_{Textos.NombreArchivo(doc.Tipo)}{doc.Extension}", CompressionLevel.Fastest);
                await using var s = entrada.Open();
                await s.WriteAsync(datos);
            }
        }
        bitacora.RegistrarRH(AccionesBitacora.ExpedienteDescargado, id);
        await db.SaveChangesAsync();
        var nombre = $"Expediente_{id}_{ProcesadorArchivos.NombreSeguro(c.NombreCompleto).Replace(' ', '_')}.zip";
        return File(memoria.ToArray(), "application/zip", nombre);
    }

    // ---------- Revisión ----------

    public async Task<IActionResult> OnPostAprobarAsync(int id, int documentoId)
    {
        var c = await CargarAsync(id);
        var doc = c?.Documentos.FirstOrDefault(d => d.Id == documentoId);
        if (c is null || doc is null)
            return NotFound();
        await expedientes.AprobarAsync(c, doc, User.UsuarioId());
        TempData["Exito"] = Expedientes.EstaCompleto(c)
            ? $"{Textos.Nombre(doc.Tipo)} aprobado. ¡El expediente está completo! El enlace se cerró automáticamente."
            : $"{Textos.Nombre(doc.Tipo)} aprobado.";
        return Redirect($"/rh/candidato/{id}#documentos");
    }

    public async Task<IActionResult> OnPostRechazarAsync(int id, int documentoId, string? motivo)
    {
        var c = await CargarAsync(id);
        var doc = c?.Documentos.FirstOrDefault(d => d.Id == documentoId);
        if (c is null || doc is null)
            return NotFound();
        var motivoLimpio = Validaciones.LimpiarTexto(motivo, 500);
        if (motivoLimpio.Length < 3)
        {
            TempData["Error"] = "Escribe el motivo del rechazo para que el colaborador sepa qué corregir.";
            return Redirect($"/rh/candidato/{id}#doc-{doc.Id}");
        }
        await expedientes.RechazarAsync(c, doc, motivoLimpio, User.UsuarioId());

        var primerNombre = c.NombreCompleto.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
        var vigente = c.EnlaceActivo && c.EnlaceVenceUtc > reloj.AhoraUtc;
        TempData["Exito"] = $"{Textos.Nombre(doc.Tipo)} rechazado. Avísale al colaborador por WhatsApp.";
        TempData["MensajeRechazo"] =
            $"Hola {primerNombre}, revisamos tu documento \"{Textos.Nombre(doc.Tipo)}\" y necesitamos que lo vuelvas a subir.\n" +
            $"Motivo: {motivoLimpio}\n" +
            (vigente
                ? $"Usa el mismo enlace que te enviamos (funciona hasta el {reloj.FechaHora(c.EnlaceVenceUtc)})."
                : "Tu enlace ya no está activo; en un momento te enviamos uno para que puedas subirlo.");
        return Redirect($"/rh/candidato/{id}#documentos");
    }

    // ---------- Enlace ----------

    public async Task<IActionResult> OnPostExtenderAsync(int id)
    {
        var c = await CargarAsync(id);
        if (c is null) return NotFound();
        if (c.Estado != EstadoCandidato.EnProceso)
        {
            TempData["Error"] = "El candidato ya está marcado como contratado; su enlace no se puede reactivar.";
            return Redirect($"/rh/candidato/{id}");
        }
        await expedientes.ExtenderEnlaceAsync(c);
        TempData["Exito"] = $"Enlace extendido hasta el {reloj.FechaHora(c.EnlaceVenceUtc)}. Sigue siendo el mismo enlace.";
        return Redirect($"/rh/candidato/{id}");
    }

    public async Task<IActionResult> OnPostRegenerarAsync(int id)
    {
        var c = await CargarAsync(id);
        if (c is null) return NotFound();
        if (c.Estado != EstadoCandidato.EnProceso)
        {
            TempData["Error"] = "El candidato ya está marcado como contratado; no se le puede generar un enlace.";
            return Redirect($"/rh/candidato/{id}");
        }
        var token = await expedientes.RegenerarEnlaceAsync(c);
        TempData["TokenNuevo"] = token;
        return Redirect($"/rh/enlace/{id}");
    }

    public async Task<IActionResult> OnPostDesactivarAsync(int id)
    {
        var c = await CargarAsync(id);
        if (c is null) return NotFound();
        await expedientes.DesactivarEnlaceAsync(c);
        TempData["Exito"] = "El enlace se desactivó. El colaborador ya no puede entrar.";
        return Redirect($"/rh/candidato/{id}");
    }

    // ---------- Cierre del proceso ----------

    public async Task<IActionResult> OnPostContratadoAsync(int id)
    {
        var c = await CargarAsync(id);
        if (c is null) return NotFound();
        await expedientes.MarcarContratadoAsync(c);
        TempData["Exito"] = "Marcado como contratado. Su expediente se conserva hasta que RH decida eliminarlo.";
        return Redirect($"/rh/candidato/{id}");
    }

    public async Task<IActionResult> OnPostNoContratadoAsync(int id, bool confirmar)
    {
        var c = await CargarAsync(id);
        if (c is null) return NotFound();
        if (c.Estado != EstadoCandidato.EnProceso)
        {
            TempData["Error"] = "Este candidato ya está marcado como contratado. Si quieres borrar su expediente, usa \"Eliminar expediente\".";
            return Redirect($"/rh/candidato/{id}");
        }
        if (!confirmar)
        {
            TempData["Error"] = "Para eliminar marca la casilla de confirmación.";
            return Redirect($"/rh/candidato/{id}#cierre");
        }
        var nombre = c.NombreCompleto;
        await expedientes.EliminarAsync(c, porNoContratado: true);
        TempData["Exito"] = $"{nombre}: marcado como no contratado. Su enlace se cerró y sus datos y documentos se eliminaron.";
        return Redirect("/rh");
    }

    public async Task<IActionResult> OnPostEliminarAsync(int id, bool confirmar)
    {
        var c = await CargarAsync(id);
        if (c is null) return NotFound();
        if (!confirmar)
        {
            TempData["Error"] = "Para eliminar marca la casilla de confirmación.";
            return Redirect($"/rh/candidato/{id}#cierre");
        }
        var nombre = c.NombreCompleto;
        await expedientes.EliminarAsync(c, porNoContratado: false);
        TempData["Exito"] = $"El expediente de {nombre} se eliminó por completo.";
        return Redirect("/rh");
    }

    public Documento? DocumentoDe(TipoDocumento tipo) => Candidato.Documentos.FirstOrDefault(d => d.Tipo == tipo);
}
