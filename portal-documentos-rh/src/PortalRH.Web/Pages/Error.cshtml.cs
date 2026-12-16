using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace PortalRH.Web.Pages;

[IgnoreAntiforgeryToken]
public class ErrorModel : PageModel
{
    public string Titulo { get; private set; } = "Ocurrió un problema";
    public string Mensaje { get; private set; } = "Intenta de nuevo en unos minutos. Si el problema sigue, avisa a Recursos Humanos.";

    public void OnGet(int? codigo) => Configurar(codigo);
    public void OnPost(int? codigo) => Configurar(codigo);

    private void Configurar(int? codigo)
    {
        switch (codigo)
        {
            case 404:
                Titulo = "Página no encontrada";
                Mensaje = "La dirección no existe. Revisa el enlace que te enviaron.";
                break;
            case 413:
                Titulo = "Archivo demasiado grande";
                Mensaje = "Los archivos que intentaste subir pesan demasiado. Cada archivo puede pesar como máximo 10 MB.";
                break;
            case 429:
                Titulo = "Demasiados intentos";
                Mensaje = "Hiciste muchos intentos en poco tiempo. Espera unos minutos y vuelve a intentarlo.";
                break;
            case 400:
                Titulo = "Solicitud no válida";
                Mensaje = "La página pudo haber caducado. Vuelve atrás, recarga la página e inténtalo de nuevo.";
                break;
        }
    }
}
