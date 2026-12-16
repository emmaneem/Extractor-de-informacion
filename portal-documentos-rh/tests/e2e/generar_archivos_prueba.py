"""Genera documentos FICTICIOS para la prueba con navegador. Requiere Pillow."""
import sys, os, zipfile
from PIL import Image, ImageDraw, ImageFont

destino = sys.argv[1] if len(sys.argv) > 1 else os.path.join(os.path.dirname(__file__), "archivos")
os.makedirs(destino, exist_ok=True)
os.chdir(destino)

def tarjeta(texto, color):
    im = Image.new("RGB", (1600, 1000), color)
    d = ImageDraw.Draw(im)
    try:
        f = ImageFont.truetype("DejaVuSans-Bold.ttf", 90)
    except OSError:
        f = ImageFont.load_default()
    d.rectangle([40, 40, 1560, 960], outline="black", width=12)
    d.text((100, 120), texto, fill="black", font=f)
    d.text((100, 300), "DOCUMENTO FICTICIO", fill="darkred", font=f)
    d.text((100, 480), "SOLO PRUEBAS", fill="black", font=f)
    return im

# Foto girada con la etiqueta EXIF que ponen los celulares (debe verse derecha en el PDF).
exif = Image.Exif(); exif[0x0112] = 6
tarjeta("FRENTE INE", (200, 220, 255)).rotate(90, expand=True).save("ine_frente_exif6.jpg", quality=90, exif=exif.tobytes())
tarjeta("REVERSO INE", (255, 230, 200)).save("ine_reverso.png")
tarjeta("COMPROBANTE", (230, 255, 230)).save("comprobante.jpg", quality=90)
Image.new("RGB", (100, 80), "white").save("muy_pequena.jpg")
tarjeta("CURP FICTICIA", (255, 255, 255)).save("curp.pdf")
pdf = open("curp.pdf", "rb").read()
open("con_javascript.pdf", "wb").write(pdf.replace(b"%%EOF", b"1 0 obj << /S /JavaScript /JS (app.alert(1)) >> endobj\n%%EOF"))
open("programa.pdf", "wb").write(b"MZ\x90\x00" + b"\x00" * 200)  # "ejecutable" renombrado

def docx(nombre, extra=None, macro=False):
    tipo = "ms-word.document.macroEnabled.main+xml" if macro else "vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"
    with zipfile.ZipFile(nombre, "w", zipfile.ZIP_DEFLATED) as z:
        z.writestr("[Content_Types].xml", f'<?xml version="1.0" encoding="UTF-8"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/{tipo}"/></Types>')
        z.writestr("_rels/.rels", '<?xml version="1.0" encoding="UTF-8"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>')
        z.writestr("word/document.xml", '<?xml version="1.0" encoding="UTF-8"?><w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body><w:p><w:r><w:t>CV ficticio para pruebas</w:t></w:r></w:p></w:body></w:document>')
        if macro:
            z.writestr("word/vbaProject.bin", b"\x00" * 100)
        if extra:
            z.writestr(*extra)

docx("cv.docx")
docx("cv_macros.docx", macro=True)
docx("cv_con_exe.docx", extra=("word/media/image1.png", b"MZ" + b"\x00" * 100))
print("Archivos ficticios generados en", destino)
