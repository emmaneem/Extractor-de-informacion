# Informe de revisión continua — prototipo 0.3.1

## Alcance y decisiones

Se revisó la versión 0.3 del repositorio en varias pasadas: reproducción inicial, análisis de límites y validadores, correcciones focalizadas y repetición de pruebas. Se utilizaron únicamente datos ficticios. No se cambió el objetivo de la Etapa 1 ni los límites de 20 MB y 12 páginas.

El propietario decidió:

- Conservar visibles las CURP y RFC con fecha imposible y marcarlos **REVISAR**.
- Reducir la resolución de una página PDF escaneada demasiado grande antes de renderizarla y marcar los campos obtenidos por ese OCR **REVISAR**.
- Mantener `pypdf 6.20.1` por ahora. La alerta de dependencias queda abierta.

## Hallazgos y cambios

### Fecha de CURP y RFC

Antes, una CURP ficticia con `010229` y dígito verificador coherente y un RFC ficticio con la misma fecha se aceptaban como válidos, aunque el 29 de febrero de 2001 no existió. El validador comprobaba mes y día usando el año 2004, sin mirar los dos dígitos de año del identificador.

Ahora se comprueba `AAMMDD` completo. Como el siglo puede ser ambiguo, se aceptará la fecha si existe en alguno de los dos siglos posibles; por ejemplo, `000229` puede corresponder al año 2000. Los identificadores con fecha imposible permanecen visibles y reciben **REVISAR**. Se añadieron pruebas para fechas bisiestas y no bisiestas.

### Tamaño de páginas PDF escaneadas

Antes, PDFium renderizaba cada página a 300 DPI y solo después se aplicaba el control de tamaño de la imagen. Un PDF pequeño en bytes con una página de dimensiones grandes podía exigir cientos de millones de píxeles. Una página ficticia de 2000 × 2000 puntos habría generado alrededor de 69 millones de píxeles a 300 DPI.

Ahora se calcula la escala antes de renderizar. Se mantiene 300 DPI para páginas normales; en páginas grandes se reduce la escala para quedar bajo aproximadamente 12 millones de píxeles. También se limita cada lado de la imagen. La reducción produce un aviso con el DPI aproximado y marca **REVISAR** todos los campos que ese OCR haya encontrado. Dimensiones inválidas o extremas que ni siquiera permitan una imagen útil se rechazan con un mensaje claro.

## Validación ejecutada

| Comprobación | Resultado |
| --- | --- |
| `pruebas.py` con Python 3.12 y Tesseract con `spa`, `eng` y `configs/tsv` | 49 de 49 aprobadas |
| `verificar_paquete.py` con documentos ficticios 01–17 | 17 de 17 aprobados |
| PDF ficticio de 12 páginas procesado completo | 7 campos reconocidos; 17,24 s; pico del proceso Python de 178,5 MiB |
| PDF grande ficticio con OCR simulado | La resolución se redujo antes de renderizar y el campo extraído quedó **REVISAR** |
| CURP y RFC ficticios con 29/02/2001 | Conservados y marcados **REVISAR** |
| Auditoría `pip-audit` de `requirements.txt` | 14 alertas conocidas en `pypdf 6.20.1` |

La medición de memoria corresponde al proceso Python en este Linux; no incluye necesariamente el consumo máximo del proceso Tesseract ni predice el rendimiento en la computadora Windows. Las pruebas de interfaz gráfica, portapapeles `Win+V`, ejecución desde USB y construcción del `.exe` siguen pendientes de comprobación física en Windows.

## Dependencia pendiente

`pip-audit` informó 14 CVE para `pypdf 6.20.1`: CVE-2026-113786, CVE-2026-113791, CVE-2026-113790, CVE-2026-113789, CVE-2026-115572, CVE-2026-115585, CVE-2026-115580, CVE-2026-119208, CVE-2026-119206, CVE-2026-119209, CVE-2026-119207, CVE-2026-119203, CVE-2026-119205 y CVE-2026-119204. La versión 6.21.4 aparece como la versión que reúne las correcciones indicadas. El propietario eligió conservar 6.20.1 por ahora; no se debe presentar esta dependencia como auditada sin alertas. El paquete 0.3.1 es para pruebas con los documentos ficticios incluidos.

## Trabajo posterior

Cuando se decida actualizar `pypdf`, habrá que renovar las bibliotecas Windows del paquete y repetir las pruebas. La verificación de integridad opcional de una futura carpeta OCR, así como las comprobaciones físicas de Windows, continúan pendientes. Ningún resultado de esta revisión demuestra que la versión sea segura para expedientes reales.
