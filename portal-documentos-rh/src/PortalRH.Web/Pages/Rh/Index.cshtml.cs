using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using PortalRH.Web.Datos;
using PortalRH.Web.Servicios;

namespace PortalRH.Web.Pages.Rh;

public sealed record FilaCandidato(
    int Id,
    string NombreCompleto,
    string Vacante,
    EstadoCandidato Estado,
    bool EnlaceActivo,
    DateTime EnlaceVenceUtc,
    bool DatosCapturados,
    int Recibidos,
    int PorRevisar,
    int Aprobados,
    int Rechazados,
    DateTime ActualizadoUtc);

public class IndexModel(PortalDbContext db, Reloj reloj) : PageModel
{
    public List<FilaCandidato> Filas { get; private set; } = [];
    public string Filtro { get; private set; } = "proceso";
    public string? Buscar { get; private set; }

    public async Task OnGetAsync(string? filtro, string? buscar)
    {
        Filtro = filtro is "contratados" or "todos" or "revisar" ? filtro : "proceso";
        Buscar = string.IsNullOrWhiteSpace(buscar) ? null : buscar.Trim();

        var consulta = db.Candidatos.AsNoTracking();
        consulta = Filtro switch
        {
            "contratados" => consulta.Where(c => c.Estado == EstadoCandidato.Contratado),
            "todos" => consulta,
            "revisar" => consulta.Where(c => c.Documentos.Any(d => d.Estado == EstadoDocumento.EnRevision)),
            _ => consulta.Where(c => c.Estado == EstadoCandidato.EnProceso),
        };
        if (Buscar is not null)
            consulta = consulta.Where(c => c.NombreCompleto.Contains(Buscar) || c.Vacante.Contains(Buscar));

        Filas = await consulta
            .OrderByDescending(c => c.Documentos.Any(d => d.Estado == EstadoDocumento.EnRevision))
            .ThenByDescending(c => c.ActualizadoUtc)
            .Select(c => new FilaCandidato(
                c.Id, c.NombreCompleto, c.Vacante, c.Estado, c.EnlaceActivo, c.EnlaceVenceUtc,
                c.DatosCapturadosUtc != null,
                c.Documentos.Count,
                c.Documentos.Count(d => d.Estado == EstadoDocumento.EnRevision),
                c.Documentos.Count(d => d.Estado == EstadoDocumento.Aprobado),
                c.Documentos.Count(d => d.Estado == EstadoDocumento.Rechazado),
                c.ActualizadoUtc))
            .Take(500)
            .ToListAsync();
    }

    public (string Texto, string Clase) Situacion(FilaCandidato f)
    {
        if (f.Estado == EstadoCandidato.Contratado) return ("Contratado", "etiqueta aprobado");
        if (f.Aprobados == Textos.DocumentosRequeridos.Length && f.DatosCapturados) return ("Completo", "etiqueta aprobado");
        if (f.PorRevisar > 0) return ("Por revisar", "etiqueta revision");
        if (!f.EnlaceActivo) return ("Enlace desactivado", "etiqueta pendiente");
        if (f.EnlaceVenceUtc <= reloj.AhoraUtc) return ("Enlace vencido", "etiqueta rechazado");
        if (f.Rechazados > 0) return ("Esperando correcciones", "etiqueta rechazado");
        return ("Esperando documentos", "etiqueta pendiente");
    }
}
