using PortalRH.Web.Servicios;

namespace PortalRH.Tests;

// Todos los datos son ficticios.
public class ValidacionesTests
{
    [Theory]
    [InlineData("PEPJ900101HDFRRN09")]
    [InlineData("pepj900101hdfrrn09")]          // minúsculas
    [InlineData(" PEPJ 900101 HDFRRN09 ")]      // espacios
    public void CurpValida(string curp) => Assert.Null(Validaciones.ErrorCurp(curp));

    [Theory]
    [InlineData("", "Escribe")]
    [InlineData("PEPJ900101HDFRRN0", "18 caracteres")]
    [InlineData("PEPJ900101HDFRRN08", "último dígito")]   // dígito verificador incorrecto
    [InlineData("PEPJ901301HDFRRN09", "fecha")]           // mes 13
    [InlineData("PEPJ900230HDFRRN09", "fecha")]           // 30 de febrero
    [InlineData("PEPJ900101HZZRRN09", "formato")]         // entidad inexistente
    [InlineData("PEPJ900101QDFRRN09", "formato")]         // sexo inválido
    public void CurpInvalida(string curp, string fragmento) =>
        Assert.Contains(fragmento, Validaciones.ErrorCurp(curp));

    [Fact]
    public void DigitoVerificadorCurp() => Assert.Equal(9, Validaciones.DigitoVerificadorCurp("PEPJ900101HDFRRN09"));

    [Theory]
    [InlineData("PEPJ900101AB1")]
    [InlineData("pepj900101ab1")]
    [InlineData("ÑAPE000229AB1")]   // 29 de febrero de 2000
    [InlineData("PE&J900101ABA")]
    public void RfcValido(string rfc) => Assert.Null(Validaciones.ErrorRfc(rfc));

    [Theory]
    [InlineData("PEPJ900101", "13 caracteres")]       // sin homoclave
    [InlineData("PEP900101AB1", "13 caracteres")]     // persona moral
    [InlineData("PEPJ901301AB1", "fecha")]
    [InlineData("PEPJ9001011B$", "formato")]
    public void RfcInvalido(string rfc, string fragmento) =>
        Assert.Contains(fragmento, Validaciones.ErrorRfc(rfc));

    [Theory]
    [InlineData("12345678903", null)]
    [InlineData("1234567890", "11 números")]
    [InlineData("1234567890A", "11 números")]
    public void Nss(string nss, string? fragmento)
    {
        var error = Validaciones.ErrorNss(nss);
        if (fragmento is null) Assert.Null(error); else Assert.Contains(fragmento, error);
    }

    [Fact]
    public void ObservacionesNoBloquean()
    {
        Assert.Empty(Validaciones.Observaciones("PEPJ900101HDFRRN09", "PEPJ900101AB1", "12345678903"));
        var obs = Validaciones.Observaciones("PEPJ900101HDFRRN09", "PEPX900101AB1", "12345678901");
        Assert.Equal(2, obs.Count);
    }

    [Theory]
    [InlineData("55 1234 5678", "525512345678")]
    [InlineData("(55) 1234-5678", "525512345678")]
    [InlineData("+52 55 1234 5678", "525512345678")]
    [InlineData("+52 1 55 1234 5678", "525512345678")]
    public void WhatsAppValido(string entrada, string esperado)
    {
        Assert.Equal(esperado, Validaciones.NormalizarWhatsApp(entrada, out var error));
        Assert.Null(error);
    }

    [Theory]
    [InlineData("123")]
    [InlineData("+1 555 123 4567 8")]
    public void WhatsAppInvalido(string entrada)
    {
        Assert.Null(Validaciones.NormalizarWhatsApp(entrada, out var error));
        Assert.NotNull(error);
    }

    [Theory]
    [InlineData("persona@example.com", true)]
    [InlineData("persona@example", false)]
    [InlineData("Nombre <persona@example.com>", false)]
    [InlineData("no es correo", false)]
    public void Correo(string correo, bool valido) => Assert.Equal(valido, Validaciones.ErrorCorreo(correo) is null);

    [Theory]
    [InlineData("José María", true)]
    [InlineData("O'Connor", true)]
    [InlineData("Pérez-Gómez", true)]
    [InlineData("<script>", false)]
    [InlineData("Juan123", false)]
    public void Nombres(string nombre, bool valido) => Assert.Equal(valido, Validaciones.ErrorNombre(nombre, "nombre") is null);
}
