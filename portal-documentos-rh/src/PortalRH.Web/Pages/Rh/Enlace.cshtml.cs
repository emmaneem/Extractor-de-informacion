using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using PortalRH.Web.Configuracion;
using PortalRH.Web.Datos;
using PortalRH.Web.Servicios;

namespace PortalRH.Web.Pages.Rh;

/// <summary>
/// Muestra el enlace recién generado. Solo se puede ver una vez: en la base
/// de datos no se guarda el enlace, solo su huella. Si se pierde, se genera otro.
/// </summary>
public class EnlaceModel(PortalDbContext db, Enlaces enlaces, Reloj reloj, IOptions<OpcionesPortal> opciones) : PageModel
{
    public Candidato? Candidato { get; private set; }
    public string? UrlEnlace { get; private set; }
    public string? Mensaje { get; private set; }
    public string? ChatWhatsApp { get; private set; }

    public async Task<IActionResult> OnGetAsync(int id)
    {
        Candidato = await db.Candidatos.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id);
        if (Candidato is null)
            return NotFound();

        ChatWhatsApp = $"https://wa.me/{Candidato.WhatsApp}";
        if (TempData["TokenNuevo"] is string token && Enlaces.FormatoValido(token)
            && Enlaces.Huella(token).AsSpan().SequenceEqual(Candidato.TokenHash))
        {
            UrlEnlace = enlaces.UrlPara(token);
            var primerNombre = Candidato.NombreCompleto.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault();
            Mensaje =
                $"Hola {primerNombre}, te escribimos de Recursos Humanos de {opciones.Value.NombreEmpresa}. " +
                $"Para continuar con tu proceso para la vacante \"{Candidato.Vacante}\", sube tus documentos en este enlace personal:\n\n" +
                $"{UrlEnlace}\n\n" +
                $"El enlace funciona hasta el {reloj.FechaHora(Candidato.EnlaceVenceUtc)}. Es solo para ti: no lo compartas.";
        }
        return Page();
    }
}
