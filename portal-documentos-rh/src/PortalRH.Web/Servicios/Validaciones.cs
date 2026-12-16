using System.Globalization;
using System.Net.Mail;
using System.Text;
using System.Text.RegularExpressions;

namespace PortalRH.Web.Servicios;

/// <summary>
/// Revisa el formato de los datos que se escriben a mano. Es un "corrector",
/// no una verificación oficial: no consulta RENAPO, SAT ni IMSS.
/// </summary>
public static partial class Validaciones
{
    private const string CaracteresCurp = "0123456789ABCDEFGHIJKLMNÑOPQRSTUVWXYZ";

    private static readonly HashSet<string> EntidadesCurp =
    [
        "AS", "BC", "BS", "CC", "CL", "CM", "CS", "CH", "DF", "DG", "GT", "GR", "HG", "JC", "MC", "MN",
        "MS", "NT", "NL", "OC", "PL", "QT", "QR", "SP", "SL", "SR", "TC", "TS", "TL", "VZ", "YN", "ZS", "NE",
    ];

    [GeneratedRegex(@"^[A-Z][AEIOUX][A-Z]{2}\d{6}[HMX][A-Z]{2}[B-DF-HJ-NP-TV-Z]{3}[A-Z\d]\d$")]
    private static partial Regex PatronCurp();

    [GeneratedRegex(@"^[A-ZÑ&]{4}\d{6}[A-Z\d]{2}[A\d]$")]
    private static partial Regex PatronRfcFisica();

    [GeneratedRegex(@"^\d{11}$")]
    private static partial Regex PatronNss();

    [GeneratedRegex(@"^[\p{L}][\p{L}\p{M} '.\-]{0,79}$")]
    private static partial Regex PatronNombre();

    /// <summary>Quita espacios y pasa a mayúsculas.</summary>
    public static string Normalizar(string? valor) =>
        string.Concat((valor ?? "").Where(c => !char.IsWhiteSpace(c) && c != '-')).ToUpperInvariant();

    /// <summary>Limpia un nombre: espacios repetidos y orillas.</summary>
    public static string LimpiarNombre(string? valor) =>
        string.Join(' ', (valor ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    public static string? ErrorNombre(string? valor, string campo, bool obligatorio = true)
    {
        var limpio = LimpiarNombre(valor);
        if (limpio.Length == 0)
            return obligatorio ? $"Escribe {campo}." : null;
        if (limpio.Length > 80 || !PatronNombre().IsMatch(limpio))
            return $"Revisa {campo}: usa solo letras y espacios.";
        return null;
    }

    public static string? ErrorCurp(string? valor)
    {
        var curp = Normalizar(valor);
        if (curp.Length == 0) return "Escribe tu CURP.";
        if (curp.Length != 18) return $"La CURP debe tener 18 caracteres (escribiste {curp.Length}).";
        if (!PatronCurp().IsMatch(curp) || !EntidadesCurp.Contains(curp.Substring(11, 2)))
            return "La CURP no tiene el formato correcto. Revísala contra tu documento.";
        if (!FechaCurpValida(curp))
            return "La fecha de nacimiento dentro de la CURP no es válida. Revísala.";
        if (DigitoVerificadorCurp(curp) != curp[17] - '0')
            return "La CURP parece tener un error de captura (su último dígito no corresponde). Revísala.";
        return null;
    }

    public static string? ErrorRfc(string? valor)
    {
        var rfc = Normalizar(valor);
        if (rfc.Length == 0) return "Escribe tu RFC.";
        if (rfc.Length != 13) return $"El RFC de persona física debe tener 13 caracteres, con homoclave (escribiste {rfc.Length}).";
        if (!PatronRfcFisica().IsMatch(rfc))
            return "El RFC no tiene el formato correcto. Revísalo contra tu constancia.";
        if (!FechaYYMMDDValida(rfc.AsSpan(4, 6)))
            return "La fecha dentro del RFC no es válida. Revísalo.";
        return null;
    }

    public static string? ErrorNss(string? valor)
    {
        var nss = Normalizar(valor);
        if (nss.Length == 0) return "Escribe tu NSS.";
        if (!PatronNss().IsMatch(nss)) return $"El NSS debe tener 11 números (escribiste {nss.Length} caracteres).";
        return null;
    }

    /// <summary>
    /// Avisos que no impiden guardar, pero que RH debe revisar contra los documentos.
    /// </summary>
    public static List<string> Observaciones(string? curp, string? rfc, string? nss)
    {
        var lista = new List<string>();
        if (!string.IsNullOrEmpty(nss) && PatronNss().IsMatch(nss) && !LuhnValido(nss))
            lista.Add("El último dígito del NSS no corresponde al cálculo habitual del IMSS. Compáralo con el documento.");
        if (!string.IsNullOrEmpty(curp) && !string.IsNullOrEmpty(rfc) && curp.Length >= 10 && rfc.Length >= 10
            && !string.Equals(curp[..10], rfc[..10], StringComparison.Ordinal))
            lista.Add("Los primeros 10 caracteres de la CURP y del RFC no coinciden. Puede ser correcto en casos especiales, pero conviene revisarlo.");
        return lista;
    }

    public static int DigitoVerificadorCurp(string curp)
    {
        var suma = 0;
        for (var i = 0; i < 17; i++)
        {
            var valor = CaracteresCurp.IndexOf(curp[i]);
            if (valor < 0) return -1;
            suma += valor * (18 - i);
        }
        return (10 - suma % 10) % 10;
    }

    public static bool LuhnValido(string digitos)
    {
        var suma = 0;
        var duplicar = false;
        for (var i = digitos.Length - 1; i >= 0; i--)
        {
            var d = digitos[i] - '0';
            if (duplicar) { d *= 2; if (d > 9) d -= 9; }
            suma += d;
            duplicar = !duplicar;
        }
        return suma % 10 == 0;
    }

    private static bool FechaCurpValida(string curp)
    {
        var anio2 = int.Parse(curp.AsSpan(4, 2), CultureInfo.InvariantCulture);
        // Posición 17: número = nacido antes de 2000; letra = nacido de 2000 en adelante.
        var anio = char.IsDigit(curp[16]) ? 1900 + anio2 : 2000 + anio2;
        var mes = int.Parse(curp.AsSpan(6, 2), CultureInfo.InvariantCulture);
        var dia = int.Parse(curp.AsSpan(8, 2), CultureInfo.InvariantCulture);
        return mes is >= 1 and <= 12 && dia >= 1 && dia <= DateTime.DaysInMonth(anio, mes);
    }

    private static bool FechaYYMMDDValida(ReadOnlySpan<char> fecha)
    {
        var anio2 = int.Parse(fecha[..2], CultureInfo.InvariantCulture);
        var mes = int.Parse(fecha.Slice(2, 2), CultureInfo.InvariantCulture);
        var dia = int.Parse(fecha.Slice(4, 2), CultureInfo.InvariantCulture);
        if (mes is < 1 or > 12 || dia < 1) return false;
        // El RFC no indica el siglo: se acepta si la fecha existe en 19xx o en 20xx.
        return dia <= DateTime.DaysInMonth(1900 + anio2, mes) || dia <= DateTime.DaysInMonth(2000 + anio2, mes);
    }

    /// <summary>
    /// Acepta 10 dígitos (número de México) o 12 dígitos que empiezan con 52.
    /// Devuelve el número en formato internacional sin "+" (52XXXXXXXXXX).
    /// </summary>
    public static string? NormalizarWhatsApp(string? valor, out string? error)
    {
        var digitos = new string((valor ?? "").Where(char.IsDigit).ToArray());
        if (digitos.Length == 10) { error = null; return "52" + digitos; }
        if (digitos.Length == 12 && digitos.StartsWith("52", StringComparison.Ordinal)) { error = null; return digitos; }
        if (digitos.Length == 13 && digitos.StartsWith("521", StringComparison.Ordinal)) { error = null; return "52" + digitos[3..]; }
        error = "Escribe el número de WhatsApp a 10 dígitos (por ejemplo 55 1234 5678).";
        return null;
    }

    public static string FormatearWhatsApp(string normalizado) =>
        normalizado.Length == 12
            ? $"+52 {normalizado.Substring(2, 2)} {normalizado.Substring(4, 4)} {normalizado.Substring(8, 4)}"
            : normalizado;

    public static string? ErrorCorreo(string? valor)
    {
        var correo = (valor ?? "").Trim();
        if (correo.Length == 0) return "Escribe el correo electrónico.";
        if (correo.Length > 254 || correo.Contains(' ') || !MailAddress.TryCreate(correo, out var direccion)
            || !string.Equals(direccion.Address, correo, StringComparison.OrdinalIgnoreCase)
            || !direccion.Host.Contains('.'))
            return "El correo electrónico no tiene un formato válido.";
        return null;
    }

    /// <summary>Texto libre corto (vacante, nombre completo): sin caracteres de control.</summary>
    public static string LimpiarTexto(string? valor, int maximo)
    {
        var sb = new StringBuilder();
        foreach (var c in (valor ?? "").Trim())
            if (!char.IsControl(c)) sb.Append(c);
        var texto = LimpiarNombre(sb.ToString());
        return texto.Length > maximo ? texto[..maximo] : texto;
    }
}
