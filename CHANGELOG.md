# Historial de versiones

## 0.3.0 — revisión de ronda 2

- Los campos leídos por OCR se marcan **REVISAR** cuando hay baja resolución, bajo contraste o baja confianza en una palabra reconocida. El correo leído por OCR siempre se revisa porque una dirección truncada puede seguir pareciendo válida.
- La ampliación de imágenes pequeñas considera la altura estimada del texto, limitada a 3 aumentos y al máximo de píxeles de trabajo existente.
- Los avisos del resultado permanecen visibles al copiar; pueden seleccionarse y copiarse con la protección de portapapeles de Windows. La ruta completa del archivo se muestra al seleccionar su cuadro.
- La falta de idioma OCR o del archivo de configuración TSV produce un error visible en lugar de texto vacío.
- Se informa el número real de páginas TIFF. Si falla el OCR de una página PDF con texto digital, se conserva ese texto y se advierte.
- El aviso de una CURP corregida distingue cuando el dígito verificador coincide.
- Pillow pasa a 13.0.0 tras la auditoría de la versión anterior.
- Se incluyen pruebas de regresión y un paquete de pruebas para Windows con datos ficticios.

El prototipo sigue necesitando pruebas físicas de Windows antes de tratar datos reales. La verificación SHA-256 opcional de la carpeta OCR no forma parte de esta versión.

## 0.2.0 — versión auditada recibida

Se incorporó el código original, las pruebas y el informe de auditoría proporcionados por el propietario. Véase `INFORME_AUDITORIA.md`.
