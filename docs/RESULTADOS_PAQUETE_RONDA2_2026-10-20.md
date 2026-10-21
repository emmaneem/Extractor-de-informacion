# Ejecución del paquete de pruebas v0.2 — 20 de octubre de 2026

## Procedencia y método

Se recibió `PaquetePruebas_v0_2.zip` (SHA-256: `2834af6856752561f28f8cb4ee5bf7eac7d58d5871f8484063fa0ac1075fa7c1`). Sus 18 archivos de prueba y `LEEME.txt` se guardan en `tests/fixtures/ronda2/`. El paquete declara que todos los datos son ficticios. El informe recibido se conserva literalmente, con saltos de línea normalizados, en `docs/INFORME_CLAUDE_RONDA2_ORIGINAL.md`.

La ejecución se hizo en Linux con Python 3.12, `pypdf 6.20.1`, `pypdfium2 5.14.0`, `Pillow 12.3.0` y Tesseract 5.5.0. Tesseract disponía de `eng`, pero no de `spa`. No se modificó el código de la aplicación para esta ronda.

## Resultado

- `python pruebas.py`: 30/30 pruebas aprobadas.
- Se llamaron `read_document` y `extract_fields` con los archivos 01 a 17. Los archivos 01, 02, 03, 04, 05, 07, 12, 13, 14 y 16 produjeron los siete campos esperados y las advertencias o marcas principales previstas. Las entradas 08, 09, 10 y 17 fueron rechazadas con errores correspondientes a contraseña, límite de páginas, tamaño de imagen y formato.
- Archivo 06: se produjo el aviso de baja resolución, pero solo CURP quedó marcada `REVISAR`. El apellido materno salió `MENDO` y el correo `prueba@correo.com` sin marca, como describe el informe. Esto demuestra un error silencioso de extracción en esta muestra.
- Archivo 11: se reconocieron datos presentes en el TIFF de tres páginas y el aviso indicó tres páginas procesadas, pero la función devolvió `pages=1`.
- Archivo 15: devolvió campos vacíos y aviso de que no se reconocieron campos. En este equipo sí había OCR disponible; no verifica el comportamiento cuando falta OCR.
- Archivo 18: no se ejecutó en esta ronda. La cancelación durante OCR y el cierre de la interfaz requieren pruebas separadas, especialmente en Windows.

## Alcance

Estos resultados verifican el procesamiento de archivos ficticios mediante las funciones internas. No verifican la interfaz gráfica, los mensajes después de pulsar Copiar, el portapapeles de Windows, el ejecutable portable, el contraste visual ni la ausencia de escritura o red durante una ejecución completa. Las demás propuestas del informe siguen pendientes de comprobación o implementación.
