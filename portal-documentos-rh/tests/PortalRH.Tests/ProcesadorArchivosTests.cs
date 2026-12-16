using System.IO.Compression;
using System.Text;
using Microsoft.Extensions.Options;
using PortalRH.Web.Configuracion;
using PortalRH.Web.Datos;
using PortalRH.Web.Servicios;
using SkiaSharp;

namespace PortalRH.Tests;

public class ProcesadorArchivosTests
{
    private readonly ProcesadorArchivos _p = new(Options.Create(new OpcionesPortal { TamanoMaximoArchivoMB = 10 }));

    // ---------- Archivos de prueba generados en memoria ----------

    internal static byte[] Foto(int ancho, int alto, SKEncodedImageFormat formato = SKEncodedImageFormat.Jpeg, SKColor? color = null)
    {
        using var bmp = new SKBitmap(ancho, alto);
        using (var lienzo = new SKCanvas(bmp))
        {
            lienzo.Clear(color ?? SKColors.LightBlue);
            using var pincel = new SKPaint { Color = SKColors.Black };
            lienzo.DrawRect(10, 10, ancho / 3f, alto / 3f, pincel); // marca en la esquina superior izquierda
        }
        using var img = SKImage.FromBitmap(bmp);
        return img.Encode(formato, 90).ToArray();
    }

    internal static byte[] PdfSimple(string extra = "")
    {
        var texto = "%PDF-1.4\n1 0 obj << /Type /Catalog /Pages 2 0 R >> endobj\n" +
                    "2 0 obj << /Type /Pages /Kids [] /Count 0 >> endobj\n" + extra +
                    "trailer << /Root 1 0 R >>\n%%EOF\n";
        return Encoding.Latin1.GetBytes(texto);
    }

    internal static byte[] Docx(Action<ZipArchive>? extra = null, bool macros = false)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Escribir(string nombre, string contenido)
            {
                using var s = new StreamWriter(zip.CreateEntry(nombre).Open());
                s.Write(contenido);
            }
            var tipo = macros ? "application/vnd.ms-word.document.macroEnabled.main+xml"
                              : "application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml";
            Escribir("[Content_Types].xml", $"<Types><Override PartName=\"/word/document.xml\" ContentType=\"{tipo}\"/></Types>");
            Escribir("_rels/.rels", "<Relationships/>");
            Escribir("word/document.xml", "<w:document/>");
            extra?.Invoke(zip);
        }
        return ms.ToArray();
    }

    private static ArchivoRecibido A(byte[] datos, string nombre = "archivo") => new(nombre, datos);

    // ---------- PDF ----------

    [Fact]
    public void PdfValidoSeAcepta()
    {
        var r = _p.Procesar(TipoDocumento.Curp, [A(PdfSimple(), "mi curp.pdf")]);
        Assert.True(r.Exito, r.Error);
        Assert.Equal(".pdf", r.Archivo!.Extension);
        Assert.Equal("mi curp.pdf", r.Archivo.NombreOriginal);
        Assert.False(r.Archivo.ConvertidoDeImagen);
        Assert.Equal(64, r.Archivo.Sha256.Length);
    }

    [Theory]
    [InlineData("3 0 obj << /S /JavaScript /JS (x) >> endobj\n", "elementos activos")]
    [InlineData("3 0 obj << /Type /Action /S /Launch >> endobj\n", "elementos activos")]
    [InlineData("3 0 obj << /Type /EmbeddedFile >> endobj\n", "elementos activos")]
    [InlineData("trailer << /Encrypt 5 0 R >>\n", "contraseña")]
    public void PdfPeligrosoSeRechaza(string extra, string fragmento)
    {
        var r = _p.Procesar(TipoDocumento.Curp, [A(PdfSimple(extra))]);
        Assert.False(r.Exito);
        Assert.Contains(fragmento, r.Error);
    }

    [Fact]
    public void PdfIncompletoSeRechaza()
    {
        var datos = Encoding.Latin1.GetBytes("%PDF-1.4\n" + new string('x', 200));
        Assert.Contains("dañado", _p.Procesar(TipoDocumento.Curp, [A(datos)]).Error);
    }

    // ---------- Ejecutables y formatos no permitidos ----------

    [Theory]
    [InlineData("programa.pdf")]
    [InlineData("programa.exe")]
    [InlineData("foto.jpg")]
    public void EjecutableSeRechazaSinImportarElNombre(string nombre)
    {
        var exe = new byte[300];
        exe[0] = (byte)'M'; exe[1] = (byte)'Z';
        var r = _p.Procesar(TipoDocumento.Cv, [A(exe, nombre)]);
        Assert.False(r.Exito);
        Assert.Contains("Formato no permitido", r.Error);
    }

    [Fact]
    public void TextoPlanoSeRechaza() =>
        Assert.False(_p.Procesar(TipoDocumento.Cv, [A("hola"u8.ToArray(), "cv.txt")]).Exito);

    [Fact]
    public void ArchivoDemasiadoGrandeSeRechaza()
    {
        var grande = new byte[10 * 1024 * 1024 + 1];
        "%PDF-"u8.CopyTo(grande);
        Assert.Contains("10 MB", _p.Procesar(TipoDocumento.Curp, [A(grande)]).Error);
    }

    [Fact]
    public void ArchivoVacioSeRechaza() =>
        Assert.Contains("vacío", _p.Procesar(TipoDocumento.Curp, [A([])]).Error);

    // ---------- Word ----------

    [Fact]
    public void DocxValidoSeAcepta()
    {
        var r = _p.Procesar(TipoDocumento.Cv, [A(Docx(), "cv.docx")]);
        Assert.True(r.Exito, r.Error);
        Assert.Equal(".docx", r.Archivo!.Extension);
    }

    [Fact]
    public void DocxNoSeAceptaParaIne() =>
        Assert.Contains("No se acepta Word", _p.Procesar(TipoDocumento.Ine, [A(Docx())]).Error);

    [Fact]
    public void DocxConMacrosSeRechaza()
    {
        Assert.Contains("macros", _p.Procesar(TipoDocumento.Cv, [A(Docx(macros: true))]).Error);
        Assert.Contains("macros", _p.Procesar(TipoDocumento.Cv, [A(Docx(z => z.CreateEntry("word/vbaProject.bin")))]).Error);
    }

    [Fact]
    public void DocxConEjecutableOcultoSeRechaza()
    {
        var docx = Docx(z =>
        {
            using var s = z.CreateEntry("word/media/image1.png").Open();
            s.Write("MZ"u8);
            s.Write(new byte[100]);
        });
        Assert.Contains("programa", _p.Procesar(TipoDocumento.Cv, [A(docx)]).Error);
    }

    [Fact]
    public void DocxConObjetoIncrustadoSeRechaza() =>
        Assert.Contains("incrustados", _p.Procesar(TipoDocumento.Cv, [A(Docx(z => z.CreateEntry("word/embeddings/oleObject1.bin")))]).Error);

    [Fact]
    public void ZipQueNoEsWordSeRechaza()
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
            zip.CreateEntry("cualquier.txt");
        Assert.Contains("no es un .docx", _p.Procesar(TipoDocumento.Cv, [A(ms.ToArray())]).Error);
    }

    [Fact]
    public void BombaZipSeRechaza()
    {
        var docx = Docx(z =>
        {
            using var s = z.CreateEntry("word/relleno.xml", CompressionLevel.SmallestSize).Open();
            var ceros = new byte[1024 * 1024];
            for (var i = 0; i < 60; i++) s.Write(ceros); // 60 MB que se comprimen a casi nada
        });
        Assert.True(docx.Length < 1024 * 1024);
        Assert.False(_p.Procesar(TipoDocumento.Cv, [A(docx)]).Exito);
    }

    // ---------- Fotos ----------

    [Fact]
    public void FotosDeIneSeUnenEnUnaSolaHojaPdf()
    {
        var r = _p.Procesar(TipoDocumento.Ine,
            [A(Foto(1600, 1000), "frente.jpg"), A(Foto(1600, 1000, SKEncodedImageFormat.Png, SKColors.Bisque), "reverso.png")]);
        Assert.True(r.Exito, r.Error);
        Assert.True(r.Archivo!.ConvertidoDeImagen);
        Assert.Equal(".pdf", r.Archivo.Extension);
        Assert.Equal("frente.pdf", r.Archivo.NombreOriginal);
        var texto = Encoding.Latin1.GetString(r.Archivo.Datos);
        Assert.StartsWith("%PDF-", texto);
        Assert.Equal(1, ContarPaginas(texto));
        Assert.Contains("/DCTDecode", texto); // las fotos van como JPEG dentro del PDF (archivo ligero)
        Assert.Null(ProcesadorArchivos.RevisarPdf(r.Archivo.Datos)); // el PDF generado pasa la misma revisión
    }

    [Fact]
    public void VariasFotosDeOtroDocumentoGeneranUnaPaginaPorFoto()
    {
        var r = _p.Procesar(TipoDocumento.ComprobanteDomicilio, [A(Foto(1000, 1400)), A(Foto(1000, 1400)), A(Foto(1000, 1400))]);
        Assert.True(r.Exito, r.Error);
        Assert.Equal(3, ContarPaginas(Encoding.Latin1.GetString(r.Archivo!.Datos)));
    }

    [Fact]
    public void IneAdmiteMaximoDosFotos() =>
        Assert.Contains("máximo 2 fotos", _p.Procesar(TipoDocumento.Ine, [A(Foto(800, 500)), A(Foto(800, 500)), A(Foto(800, 500))]).Error);

    [Fact]
    public void NoSeMezclanPdfYFotos() =>
        Assert.Contains("no mezcles", _p.Procesar(TipoDocumento.Curp, [A(PdfSimple()), A(Foto(800, 500))]).Error);

    [Fact]
    public void FotoDeMuyBajaResolucionSeRechaza() =>
        Assert.Contains("baja resolución", _p.Procesar(TipoDocumento.Curp, [A(Foto(200, 150))]).Error);

    [Fact]
    public void FotoDanadaSeRechaza()
    {
        var foto = Foto(800, 600);
        var danada = foto.Take(40).ToArray(); // conserva la firma JPEG pero está truncada
        Assert.False(_p.Procesar(TipoDocumento.Curp, [A(danada)]).Exito);
    }

    [Fact]
    public void FotoGrandeSeReduce()
    {
        var (imagen, error) = ProcesadorArchivos.PrepararFoto(Foto(4000, 3000));
        Assert.Null(error);
        using (imagen)
            Assert.True(Math.Max(imagen!.Width, imagen.Height) <= 2200);
    }

    /// <summary>Agrega a un JPEG la etiqueta EXIF de orientación, como hacen los celulares.</summary>
    internal static byte[] ConOrientacionExif(byte[] jpeg, ushort orientacion)
    {
        byte[] exif =
        [
            0xFF, 0xE1, 0x00, 0x22,                         // APP1, longitud 34
            (byte)'E', (byte)'x', (byte)'i', (byte)'f', 0, 0,
            (byte)'M', (byte)'M', 0x00, 0x2A, 0, 0, 0, 8,  // TIFF big-endian, IFD en 8
            0x00, 0x01,                                     // 1 entrada
            0x01, 0x12, 0x00, 0x03, 0, 0, 0, 1,             // Orientation, SHORT, 1 valor
            (byte)(orientacion >> 8), (byte)orientacion, 0, 0,
            0, 0, 0, 0,                                     // sin más IFD
        ];
        return [.. jpeg.AsSpan(0, 2), .. exif, .. jpeg.AsSpan(2)];
    }

    [Theory]
    [InlineData(6)] // celular girado a la derecha
    [InlineData(8)] // celular girado a la izquierda
    [InlineData(3)] // de cabeza
    public void FotoGiradaSeEndereza(ushort orientacion)
    {
        // Foto horizontal con una marca oscura arriba a la izquierda.
        var jpeg = ConOrientacionExif(Foto(1000, 600), orientacion);
        var (imagen, error) = ProcesadorArchivos.PrepararFoto(jpeg);
        Assert.Null(error);
        using (imagen)
        using (var bmp = SKBitmap.FromImage(imagen!))
        {
            bool Oscuro(int x, int y) => bmp.GetPixel(x, y).Red < 80;
            switch (orientacion)
            {
                case 6: // girar 90° a la derecha: la marca queda arriba a la derecha
                    Assert.Equal((600, 1000), (bmp.Width, bmp.Height));
                    Assert.True(Oscuro(500, 100));
                    Assert.False(Oscuro(100, 100));
                    break;
                case 8: // girar 90° a la izquierda: la marca queda abajo a la izquierda
                    Assert.Equal((600, 1000), (bmp.Width, bmp.Height));
                    Assert.True(Oscuro(100, 900));
                    Assert.False(Oscuro(100, 100));
                    break;
                case 3: // 180°: la marca queda abajo a la derecha
                    Assert.Equal((1000, 600), (bmp.Width, bmp.Height));
                    Assert.True(Oscuro(900, 500));
                    Assert.False(Oscuro(100, 100));
                    break;
            }
        }
    }

    [Fact]
    public void LaFotoConvertidaNoConservaMetadatos()
    {
        var jpeg = ConOrientacionExif(Foto(1000, 600), 6);
        var r = _p.Procesar(TipoDocumento.Curp, [A(jpeg)]);
        Assert.True(r.Exito, r.Error);
        Assert.DoesNotContain("Exif", Encoding.Latin1.GetString(r.Archivo!.Datos));
    }

    [Theory]
    [InlineData("../../windows/system32/a.pdf", "a.pdf")]
    [InlineData("C:\\Users\\x\\Documents\\cv.pdf", "cv.pdf")]
    [InlineData("<script>.pdf", "script.pdf")]
    [InlineData("", "documento")]
    public void NombreSeguro(string entrada, string esperado) =>
        Assert.Equal(esperado, ProcesadorArchivos.NombreSeguro(entrada));

    private static int ContarPaginas(string pdf) =>
        System.Text.RegularExpressions.Regex.Matches(pdf, @"/Type\s*/Page(?![s\w])").Count;
}
