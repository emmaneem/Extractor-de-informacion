using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using PortalRH.Web.Datos;

namespace PortalRH.Web.Pages.Rh;

public class BitacoraModel(PortalDbContext db) : PageModel
{
    public const int PorPagina = 100;
    public List<RegistroBitacora> Registros { get; private set; } = [];
    public int Pagina { get; private set; }
    public bool HaySiguiente { get; private set; }
    public int? Expediente { get; private set; }
    public HashSet<int> Existentes { get; private set; } = [];

    public async Task OnGetAsync(int pagina = 1, int? expediente = null)
    {
        Pagina = Math.Max(1, pagina);
        Expediente = expediente;
        var consulta = db.Bitacora.AsNoTracking();
        if (expediente is not null)
            consulta = consulta.Where(r => r.CandidatoId == expediente);
        var lista = await consulta
            .OrderByDescending(r => r.Id)
            .Skip((Pagina - 1) * PorPagina)
            .Take(PorPagina + 1)
            .ToListAsync();
        HaySiguiente = lista.Count > PorPagina;
        Registros = lista.Take(PorPagina).ToList();

        var ids = Registros.Where(r => r.CandidatoId != null).Select(r => r.CandidatoId!.Value).Distinct().ToList();
        Existentes = (await db.Candidatos.AsNoTracking().Where(c => ids.Contains(c.Id)).Select(c => c.Id).ToListAsync()).ToHashSet();
    }
}
