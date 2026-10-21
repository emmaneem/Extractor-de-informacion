# Diagnóstico de la Etapa 1 — 20 de octubre de 2026

## Procedencia y alcance

Se incorporó el contenido fuente de `SistemaDocumentalPortable_v0.2_auditoria.zip` recibido del propietario (SHA-256: `1b98ed29ef42166003c18a44c4cc11b6e8c9c9c477ff093b60cc0dcaf28f993f`). El archivo ZIP original no se añadió al repositorio porque los archivos fuente se guardaron por separado. El contexto original recibido se conserva en `docs/CONTEXTO_ORIGINAL_2026-10-20.md`. La versión se identifica como prototipo 0.2 en el README y la interfaz. Este diagnóstico se hizo en Linux con Python 3.12; no sustituye las pruebas de Windows.

El informe `INFORME_AUDITORIA.md` incluido en el ZIP es un antecedente. Sus resultados se verificaron de nuevo cuando fue posible.

## Comprobaciones realizadas

- Instalación de `pypdf==6.20.1`, `pypdfium2==5.14.0` y `Pillow==12.3.0` en un entorno Python aislado: correcta.
- `python pruebas.py`: 30 pruebas ejecutadas, 30 aprobadas.
- Compilación sintáctica de `extractor.py`, `app.py` y `pruebas.py`: correcta.
- OCR de una imagen PNG con datos ficticios mediante Tesseract 5.5.0: produjo texto. En ese equipo faltaba `spa.traineddata`; Tesseract continuó con inglés y la aplicación no avisó de la ausencia del idioma español.
- TIFF ficticio de dos páginas: se procesaron las dos, pero `read_document` informó una página. El conteo se fija en `1` para toda imagen en `extractor.py`.
- Auditoría con `pip-audit` del archivo `requirements.txt`: informó ocho vulnerabilidades conocidas de `Pillow 12.3.0` (CVE-2026-112895, CVE-2026-112400, CVE-2026-112397, CVE-2026-112896, CVE-2026-112897, CVE-2026-112395, CVE-2026-112404 y CVE-2026-112899). La herramienta indicó `13.0.0` como versión de corrección. La actualización y su compatibilidad no se han probado.

Todas las pruebas de documentos usaron datos ficticios.

## Estado funcional observado

El código contiene selección de un PDF o imagen, lectura de texto digital y OCR, extracción de nombres, CURP, RFC, NSS y correo, validación parcial, advertencias de revisión, campos editables, botones de copia, progreso y cancelación. La elección de qué campos mostrar, prevista en los objetivos de la Etapa 1, todavía no está implementada. La validación completa del RFC tampoco está implementada, como ya indica el README.

Las pruebas automatizadas no miden precisión en constancias reales ni verifican la interfaz gráfica y el portapapeles de Windows. No se dispone de evidencia suficiente para usar datos personales reales o declarar estable la Etapa 1.

## Comprobaciones pendientes para un ejecutable portable

1. Construir con PyInstaller en Windows 10/11 de 64 bits y revisar los archivos generados.
2. Incluir y verificar Tesseract, sus bibliotecas y los datos `spa` y `eng` dentro de la carpeta portable.
3. Ejecutar desde USB en Windows sin Python instalado ni permisos de administrador, si la configuración del equipo lo permite.
4. Probar OCR, cancelación durante un proceso real, memoria y tiempos con documentos ficticios de distintos formatos y tamaños.
5. Comprobar que el valor copiado se pega correctamente y que no aparece en `Win + V` ni se sincroniza, según la configuración de Windows.
6. Comprobar ausencia de conexiones de red y de almacenamiento accidental de datos personales, incluyendo rastros que pueda crear el sistema operativo.

## Siguiente bloque propuesto

Primero revisar la actualización de Pillow y repetir pruebas. Después corregir el aviso del idioma OCR y el contador TIFF, con pruebas de regresión. Finalmente preparar el paquete Windows y ejecutar las pruebas físicas anteriores antes de emplear documentos reales. Este registro no implementa esas correcciones.
