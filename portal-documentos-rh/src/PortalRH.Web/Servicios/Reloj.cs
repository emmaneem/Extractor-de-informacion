using System.Globalization;
using Microsoft.Extensions.Options;
using PortalRH.Web.Configuracion;

namespace PortalRH.Web.Servicios;

/// <summary>Hora actual (en UTC) y formato de fechas en la hora de México.</summary>
public sealed class Reloj
{
    private static readonly CultureInfo Cultura = CultureInfo.GetCultureInfo("es-MX");
    private readonly TimeProvider _tiempo;
    private readonly TimeZoneInfo _zona;

    public Reloj(TimeProvider tiempo, IOptions<OpcionesPortal> opciones)
    {
        _tiempo = tiempo;
        _zona = BuscarZona(opciones.Value.ZonaHoraria);
    }

    public DateTime AhoraUtc => _tiempo.GetUtcNow().UtcDateTime;

    public DateTime ALocal(DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), _zona);

    public string Fecha(DateTime utc) => ALocal(utc).ToString("d 'de' MMMM 'de' yyyy", Cultura);

    public string FechaHora(DateTime utc) => ALocal(utc).ToString("dd/MM/yyyy HH:mm", Cultura);

    public string? FechaHora(DateTime? utc) => utc is null ? null : FechaHora(utc.Value);

    private static TimeZoneInfo BuscarZona(string id)
    {
        foreach (var candidato in new[] { id, "America/Mexico_City", "Central Standard Time (Mexico)" })
        {
            if (TimeZoneInfo.TryFindSystemTimeZoneById(candidato, out var zona))
                return zona;
        }
        return TimeZoneInfo.Utc;
    }
}
