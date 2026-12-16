using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using PortalRH.Web.Configuracion;
using PortalRH.Web.Datos;
using SkiaSharp;

namespace PortalRH.Web.Servicios;

public sealed record ArchivoRecibido(string NombreOriginal, byte[] Datos);

public sealed record ArchivoAceptado(
    byte[] Datos,
    string Extension,
    string TipoContenido,
    string NombreOriginal,
    string Sha256,
    bool ConvertidoDeImagen);

public sealed record ResultadoArchivo(ArchivoAceptado? Archivo, string? Error)
{
    public bool Exito => Archivo is not null;
    public static ResultadoArchivo Falla(string error) => new(null, error);
}

internal enum FormatoDetectado { Desconocido, Pdf, Docx, Jpeg, Png }

/// <summary>
/// Revisa lo que sube el colaborador. Decide por el CONTENIDO del archivo,
/// no por su nombre ni su extensión: un ejecutable renombrado a .pdf se rechaza.
/// Las fotos se convierten a PDF (y en el caso de la INE, frente y reverso
/// quedan en una sola hoja).
/// </summary>
public sealed partial class ProcesadorArchivos(IOptions<OpcionesPortal> opciones)
{
    public const string TipoPdf = "application/pdf";
    public const string TipoDocx = "application/vnd.openxmlformats-officedocument.wordprocessingml.document";

    private const int MaxFotosIne = 2;
    private const int MaxFotosOtros = 5;
    private const long MaxPixelesFoto = 60_000_000; // ~60 megapíxeles
    private const int MinLadoFoto = 300;
    private const int LadoMaximoSalida = 2200;
    private const int CalidadJpeg = 85;

    // Hoja carta en puntos (1/72 de pulgada).
    private const float AnchoCarta = 612f;
    private const float AltoCarta = 792f;
    private const float Margen = 36f;

    private readonly long _maximoBytes = opciones.Value.TamanoMaximoArchivoBytes;
    private readonly int _maximoMB = opciones.Value.TamanoMaximoArchivoMB;

    public static int MaximoFotos(TipoDocumento tipo) => tipo == TipoDocumento.Ine ? MaxFotosIne : MaxFotosOtros;

    public ResultadoArchivo Procesar(TipoDocumento tipo, IReadOnlyList<ArchivoRecibido> archivos)
    {
        if (archivos.Count == 0)
            return ResultadoArchivo.Falla("Elige un archivo para subir.");

        foreach (var a in archivos)
        {
            if (a.Datos.Length == 0)
                return ResultadoArchivo.Falla("Uno de los archivos está vacío.");
            if (a.Datos.Length > _maximoBytes)
                return ResultadoArchivo.Falla($"Cada archivo puede pesar como máximo {_maximoMB} MB.");
        }

        var formatos = archivos.Select(a => Detectar(a.Datos)).ToList();
        if (formatos.Any(f => f == FormatoDetectado.Desconocido))
            return ResultadoArchivo.Falla(tipo == TipoDocumento.Ine
                ? "Formato no permitido. Sube un PDF, o fotos JPG o PNG."
                : "Formato no permitido. Sube un PDF, un documento de Word (.docx), o fotos JPG o PNG.");

        var todasSonFotos = formatos.All(f => f is FormatoDetectado.Jpeg or FormatoDetectado.Png);
        if (archivos.Count > 1 && !todasSonFotos)
            return ResultadoArchivo.Falla("Sube un solo PDF o Word, o bien solo fotos (no mezcles).");

        var nombre = NombreSeguro(archivos[0].NombreOriginal);

        if (todasSonFotos)
        {
            var maximo = MaximoFotos(tipo);
            if (archivos.Count > maximo)
                return ResultadoArchivo.Falla(tipo == TipoDocumento.Ine
                    ? "Para la INE sube como máximo 2 fotos: frente y reverso."
                    : $"Puedes subir como máximo {maximo} fotos para este documento.");
            return ConvertirFotosAPdf(tipo, archivos, nombre);
        }

        var archivo = archivos[0];
        switch (formatos[0])
        {
            case FormatoDetectado.Pdf:
                var errorPdf = RevisarPdf(archivo.Datos);
                return errorPdf is not null
                    ? ResultadoArchivo.Falla(errorPdf)
                    : Aceptar(archivo.Datos, ".pdf", TipoPdf, nombre, convertido: false);

            case FormatoDetectado.Docx:
                if (tipo == TipoDocumento.Ine)
                    return ResultadoArchivo.Falla("La INE debe ser un PDF con frente y reverso, o fotos. No se acepta Word.");
                var errorDocx = RevisarDocx(archivo.Datos);
                return errorDocx is not null
                    ? ResultadoArchivo.Falla(errorDocx)
                    : Aceptar(archivo.Datos, ".docx", TipoDocx, nombre, convertido: false);

            default:
                return ResultadoArchivo.Falla("Formato no permitido.");
        }
    }

    private ResultadoArchivo Aceptar(byte[] datos, string extension, string tipoContenido, string nombre, bool convertido)
    {
        if (datos.LongLength > _maximoBytes)
            return ResultadoArchivo.Falla($"El archivo resultante supera {_maximoMB} MB. Intenta con fotos más ligeras.");
        var nombreFinal = Path.ChangeExtension(nombre, extension);
        return new ResultadoArchivo(
            new ArchivoAceptado(datos, extension, tipoContenido, nombreFinal,
                Convert.ToHexStringLower(SHA256.HashData(datos)), convertido),
            null);
    }

    internal static FormatoDetectado Detectar(ReadOnlySpan<byte> d)
    {
        if (d.Length >= 8 && d[..8].SequenceEqual(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }))
            return FormatoDetectado.Png;
        if (d.Length >= 3 && d[0] == 0xFF && d[1] == 0xD8 && d[2] == 0xFF)
            return FormatoDetectado.Jpeg;
        if (d.Length >= 4 && d[0] == 0x50 && d[1] == 0x4B && d[2] == 0x03 && d[3] == 0x04)
            return FormatoDetectado.Docx; // se confirma al abrirlo
        // La especificación permite basura antes de "%PDF-" dentro del primer kilobyte.
        var inicio = d[..Math.Min(d.Length, 1024)];
        if (inicio.IndexOf("%PDF-"u8) >= 0)
            return FormatoDetectado.Pdf;
        return FormatoDetectado.Desconocido;
    }

    [GeneratedRegex(@"/(JavaScript|JS|Launch|EmbeddedFile|RichMedia|XFA)(?![A-Za-z0-9])")]
    private static partial Regex PatronPdfActivo();

    [GeneratedRegex(@"/Encrypt(?![A-Za-z0-9])")]
    private static partial Regex PatronPdfCifrado();

    /// <summary>
    /// Revisión básica: busca marcas de contenido activo en el texto sin comprimir del PDF.
    /// No sustituye a un antivirus.
    /// </summary>
    internal static string? RevisarPdf(byte[] datos)
    {
        if (datos.Length < 64)
            return "El PDF está dañado o incompleto.";
        var texto = Encoding.Latin1.GetString(datos);
        if (!texto.Contains("%%EOF", StringComparison.Ordinal))
            return "El PDF está dañado o incompleto. Vuelve a generarlo o escanearlo.";
        if (PatronPdfCifrado().IsMatch(texto))
            return "El PDF está protegido con contraseña. Súbelo sin contraseña.";
        if (PatronPdfActivo().IsMatch(texto))
            return "El PDF contiene elementos activos (programas, archivos adjuntos o formularios dinámicos) y no se acepta. Escanéalo o imprímelo a un PDF nuevo.";
        return null;
    }

    private static readonly string[] ExtensionesPeligrosas =
    [
        ".exe", ".dll", ".com", ".bat", ".cmd", ".ps1", ".vbs", ".vbe", ".js", ".jse", ".wsf", ".wsh",
        ".jar", ".msi", ".msp", ".scr", ".hta", ".lnk", ".cpl", ".sys", ".bin",
    ];

    /// <summary>
    /// Un .docx es un ZIP. Se revisa que sea un Word real, sin macros,
    /// sin objetos incrustados y sin ejecutables, y que no sea una "bomba"
    /// (un ZIP pequeño que al abrirse ocupa gigas).
    /// </summary>
    internal static string? RevisarDocx(byte[] datos)
    {
        const string Danado = "El documento de Word está dañado o no es un .docx válido.";
        try
        {
            using var zip = new ZipArchive(new MemoryStream(datos, writable: false), ZipArchiveMode.Read);
            if (zip.Entries.Count is 0 or > 1000)
                return Danado;

            long total = 0;
            Span<byte> cabecera = stackalloc byte[2];
            bool tieneTipos = false, tieneDocumento = false;
            foreach (var entrada in zip.Entries)
            {
                var nombre = entrada.FullName.Replace('\\', '/');
                total += entrada.Length;
                if (entrada.Length > 50L * 1024 * 1024 || total > 150L * 1024 * 1024)
                    return Danado;
                if (entrada.CompressedLength > 0 && entrada.Length / entrada.CompressedLength > 200 && entrada.Length > 1024 * 1024)
                    return Danado;

                if (nombre.Equals("[Content_Types].xml", StringComparison.OrdinalIgnoreCase)) tieneTipos = true;
                if (nombre.Equals("word/document.xml", StringComparison.OrdinalIgnoreCase)) tieneDocumento = true;

                if (nombre.Contains("vbaProject", StringComparison.OrdinalIgnoreCase)
                    || nombre.Contains("vbaData", StringComparison.OrdinalIgnoreCase))
                    return "El documento de Word contiene macros y no se acepta. Guárdalo como .docx normal o como PDF.";

                if (nombre.StartsWith("word/embeddings/", StringComparison.OrdinalIgnoreCase)
                    || nombre.Contains("activeX", StringComparison.OrdinalIgnoreCase)
                    || ExtensionesPeligrosas.Contains(Path.GetExtension(nombre).ToLowerInvariant()))
                    return "El documento de Word contiene objetos o archivos incrustados y no se acepta. Guárdalo como PDF.";

                if (entrada.Length >= 2)
                {
                    using var s = entrada.Open();
                    if (s.ReadAtLeast(cabecera, 2, throwOnEndOfStream: false) == 2 && cabecera[0] == 'M' && cabecera[1] == 'Z')
                        return "El documento de Word contiene un programa incrustado y no se acepta.";
                }
            }

            if (!tieneTipos || !tieneDocumento)
                return Danado;

            var tipos = zip.GetEntry("[Content_Types].xml")!;
            using var lector = new StreamReader(tipos.Open(), Encoding.UTF8);
            var contenidoTipos = lector.ReadToEnd();
            if (contenidoTipos.Contains("macroEnabled", StringComparison.OrdinalIgnoreCase))
                return "El documento de Word contiene macros y no se acepta. Guárdalo como .docx normal o como PDF.";
            if (!contenidoTipos.Contains("wordprocessingml.document.main+xml", StringComparison.OrdinalIgnoreCase))
                return Danado;

            return null;
        }
        catch (Exception e) when (e is InvalidDataException or IOException or NotSupportedException)
        {
            return Danado;
        }
    }

    private ResultadoArchivo ConvertirFotosAPdf(TipoDocumento tipo, IReadOnlyList<ArchivoRecibido> archivos, string nombre)
    {
        var imagenes = new List<SKImage>();
        try
        {
            foreach (var a in archivos)
            {
                var (imagen, error) = PrepararFoto(a.Datos);
                if (error is not null)
                    return ResultadoArchivo.Falla(error);
                imagenes.Add(imagen!);
            }

            using var salida = new MemoryStream();
            var metadatos = new SKDocumentPdfMetadata
            {
                Title = "Documento",
                Producer = "Portal de documentos RH",
                Creator = "Portal de documentos RH",
                RasterDpi = 300,
                EncodingQuality = CalidadJpeg,
            };
            using (var pdf = SKDocument.CreatePdf(salida, metadatos))
            {
                if (tipo == TipoDocumento.Ine)
                {
                    // Frente y reverso en la misma hoja, uno arriba del otro.
                    var lienzo = pdf.BeginPage(AnchoCarta, AltoCarta);
                    var altoDisponible = (AltoCarta - Margen * 3) / 2;
                    for (var i = 0; i < imagenes.Count; i++)
                    {
                        var area = SKRect.Create(Margen, Margen + i * (altoDisponible + Margen), AnchoCarta - Margen * 2, altoDisponible);
                        Dibujar(lienzo, imagenes[i], area);
                    }
                    pdf.EndPage();
                }
                else
                {
                    foreach (var imagen in imagenes)
                    {
                        var lienzo = pdf.BeginPage(AnchoCarta, AltoCarta);
                        Dibujar(lienzo, imagen, SKRect.Create(Margen, Margen, AnchoCarta - Margen * 2, AltoCarta - Margen * 2));
                        pdf.EndPage();
                    }
                }
                pdf.Close();
            }
            return Aceptar(salida.ToArray(), ".pdf", TipoPdf, nombre, convertido: true);
        }
        finally
        {
            foreach (var i in imagenes) i.Dispose();
        }
    }

    private static void Dibujar(SKCanvas lienzo, SKImage imagen, SKRect area)
    {
        var escala = Math.Min(area.Width / imagen.Width, area.Height / imagen.Height);
        var ancho = imagen.Width * escala;
        var alto = imagen.Height * escala;
        var destino = SKRect.Create(area.Left + (area.Width - ancho) / 2, area.Top + (area.Height - alto) / 2, ancho, alto);
        lienzo.DrawImage(imagen, destino, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None));
    }

    /// <summary>
    /// Decodifica la foto, la endereza según la orientación del celular,
    /// la reduce si es muy grande y la vuelve a codificar como JPEG.
    /// Al recodificar se eliminan los metadatos (ubicación GPS, modelo de celular, etc.).
    /// </summary>
    internal static (SKImage? Imagen, string? Error) PrepararFoto(byte[] datos)
    {
        const string NoLegible = "No se pudo leer una de las fotos. Toma la foto de nuevo o súbela como PDF.";
        using var codec = SKCodec.Create(new SKMemoryStream(datos));
        if (codec is null)
            return (null, NoLegible);

        var info = codec.Info;
        if ((long)info.Width * info.Height > MaxPixelesFoto)
            return (null, "Una de las fotos es demasiado grande. Tómala con menor resolución.");
        if (Math.Min(info.Width, info.Height) < MinLadoFoto)
            return (null, "Una de las fotos tiene muy baja resolución y no se podría leer. Tómala de nuevo más cerca.");

        // Los JPEG pueden decodificarse ya reducidos (1/2, 1/4, 1/8): ahorra memoria.
        var escalaDeseada = Math.Min(1f, (float)LadoMaximoSalida / Math.Max(info.Width, info.Height));
        var tamano = codec.GetScaledDimensions(Math.Max(escalaDeseada, 0.125f));
        if (Math.Max(tamano.Width, tamano.Height) < LadoMaximoSalida && escalaDeseada < 1f)
            tamano = new SKSizeI(info.Width, info.Height);
        if (tamano.Width <= 0 || tamano.Height <= 0)
            tamano = new SKSizeI(info.Width, info.Height);

        var infoDecodificar = new SKImageInfo(tamano.Width, tamano.Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var decodificada = new SKBitmap(infoDecodificar);
        var resultado = codec.GetPixels(infoDecodificar, decodificada.GetPixels());
        if (resultado is not (SKCodecResult.Success or SKCodecResult.IncompleteInput))
            return (null, NoLegible);

        using var enderezada = Enderezar(decodificada, codec.EncodedOrigin);

        // Reducción final para que el lado mayor no pase de LadoMaximoSalida.
        var factor = Math.Min(1f, (float)LadoMaximoSalida / Math.Max(enderezada.Width, enderezada.Height));
        var ancho = Math.Max(1, (int)Math.Round(enderezada.Width * factor));
        var alto = Math.Max(1, (int)Math.Round(enderezada.Height * factor));

        var infoFinal = new SKImageInfo(ancho, alto, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var superficie = SKSurface.Create(infoFinal);
        if (superficie is null)
            return (null, NoLegible);
        superficie.Canvas.Clear(SKColors.White); // los PNG transparentes quedan con fondo blanco
        using (var temporal = SKImage.FromBitmap(enderezada))
            superficie.Canvas.DrawImage(temporal, SKRect.Create(0, 0, ancho, alto), new SKSamplingOptions(SKCubicResampler.Mitchell));
        superficie.Canvas.Flush();

        using var instantanea = superficie.Snapshot();
        using var jpeg = instantanea.Encode(SKEncodedImageFormat.Jpeg, CalidadJpeg);
        if (jpeg is null)
            return (null, NoLegible);
        // Al construir la imagen desde los bytes JPEG, el PDF los incrusta tal cual (sin inflarlos).
        var final = SKImage.FromEncodedData(jpeg);
        return final is null ? (null, NoLegible) : (final, null);
    }

    private static SKBitmap Enderezar(SKBitmap origen, SKEncodedOrigin orientacion)
    {
        if (orientacion is SKEncodedOrigin.TopLeft or SKEncodedOrigin.Default)
            return origen.Copy();

        var intercambia = orientacion is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;
        var ancho = intercambia ? origen.Height : origen.Width;
        var alto = intercambia ? origen.Width : origen.Height;

        var destino = new SKBitmap(new SKImageInfo(ancho, alto, origen.ColorType, origen.AlphaType));
        using var lienzo = new SKCanvas(destino);
        switch (orientacion)
        {
            case SKEncodedOrigin.TopRight: // espejo horizontal
                lienzo.Scale(-1, 1, ancho / 2f, 0);
                break;
            case SKEncodedOrigin.BottomRight: // 180°
                lienzo.RotateDegrees(180, ancho / 2f, alto / 2f);
                break;
            case SKEncodedOrigin.BottomLeft: // espejo vertical
                lienzo.Scale(1, -1, 0, alto / 2f);
                break;
            case SKEncodedOrigin.LeftTop: // transpuesta
                lienzo.RotateDegrees(90);
                lienzo.Scale(1, -1);
                break;
            case SKEncodedOrigin.RightTop: // 90° a la derecha
                lienzo.Translate(ancho, 0);
                lienzo.RotateDegrees(90);
                break;
            case SKEncodedOrigin.RightBottom: // transversa
                lienzo.Translate(ancho, alto);
                lienzo.RotateDegrees(90);
                lienzo.Scale(-1, 1);
                break;
            case SKEncodedOrigin.LeftBottom: // 90° a la izquierda
                lienzo.Translate(0, alto);
                lienzo.RotateDegrees(-90);
                break;
        }
        using (var imagen = SKImage.FromBitmap(origen))
            lienzo.DrawImage(imagen, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest, SKMipmapMode.None));
        lienzo.Flush();
        return destino;
    }

    /// <summary>Deja solo un nombre de archivo inofensivo para mostrarlo en pantalla.</summary>
    internal static string NombreSeguro(string? original)
    {
        var nombre = Path.GetFileName((original ?? "").Replace('\\', '/'));
        var sb = new StringBuilder();
        foreach (var c in nombre)
            if (!char.IsControl(c) && !Path.GetInvalidFileNameChars().Contains(c) && c is not ('<' or '>' or '"'))
                sb.Append(c);
        var limpio = sb.ToString().Trim().Trim('.');
        if (limpio.Length == 0) limpio = "documento";
        return limpio.Length > 120 ? limpio[..120] : limpio;
    }
}
