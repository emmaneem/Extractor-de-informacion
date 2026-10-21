INFORME RONDA 2 - Sistema Documental Portable v0.2 -> v0.3
Basado en pruebas reales en Windows (usuario) + pruebas en Linux (Tesseract 5.3.4).

REGLAS (las mismas de la ronda 1)
- 100% offline, sin red, sin telemetría, sin guardar documentos ni resultados en disco.
- Cambios mínimos y enfocados; no rediseñar. Ejecutar pruebas.py y agregar pruebas con datos ficticios.
- No tocar los límites actuales (20 MB, 12 páginas): el usuario no pasará de 3 hojas ni 20 MB.
- NO modificar nada de lo que ya funciona bien: copiado protegido de portapapeles, cancelación, progreso "OCR página X de Y", detección de CURP/RFC que no coinciden, elección de CURP cercana a la etiqueta.

PRIORIDAD ALTA

R2-1. Campos incorrectos sin marca REVISAR cuando la imagen es de baja calidad (CONFIRMADO)
Prueba: imagen 1776x557 con hoja pequeña sobre fondo gris, letras de ~7 px.
Resultado: apellido_materno "MENDO" (real MENDOZA) y correo "prueba@correo.com" (real lucia.prueba@correo.com), ambos SIN REVISAR. Solo se marcó la CURP.
Corrección:
 a) Cuando se dispare el aviso de baja resolución (o baja confianza OCR), marcar TODOS los campos obtenidos por OCR como REVISAR, no solo los identificadores.
 b) Aplicar la confianza por palabra de Tesseract también a nombre, apellidos y correo.
 c) Ampliar según el tamaño ESTIMADO del texto, no según el lado menor de la imagen: hoy esa imagen se amplía ~2.15x y el texto queda en ~15 px. Objetivo: mayúscula >= 20 px, con tope de memoria. En pruebas, ampliar 3x antes de entrar corrige el apellido (MENDOZA) pero no el correo, por lo que (a) y (b) siguen siendo necesarios.
 d) Validar la estructura del correo (usuario@dominio.ext); un correo que no cumpla o salga truncado debe marcarse REVISAR.

R2-2. Los avisos importantes desaparecen al copiar (CONFIRMADO)
Tras pulsar Copiar, el texto de estado cambia a "Dato copiado con protección de historial..." y el usuario pierde los avisos de resultado (baja resolución, REVISAR, múltiples CURP).
Corrección: separar en la interfaz el "resultado y avisos" (persistente hasta cargar otro documento o limpiar) de la confirmación de copiado (mensaje breve y temporal en otra línea).

PRIORIDAD MEDIA

R2-3. Aviso de bajo contraste y mejora de lectura
Imagen con texto gris sobre blanco (contraste ~1.9:1): se lee, pero la CURP sale con O en lugar de 0. Capturas con menos contraste no se pudieron interpretar en Windows.
Corrección: medir contraste del texto; si es menor a ~2.5:1 mostrar aviso "bajo contraste" y marcar campos REVISAR. Evaluar un realce más agresivo (estirado de histograma por percentiles, gamma, binarización adaptativa con Pillow) y compararlo con el actual mediante pruebas con imágenes de contraste decreciente.

R2-4. Mensaje de CURP "se corrigieron caracteres típicos" demasiado frecuente
Aparece en casi todos los documentos por OCR aunque el resultado final sea correcto.
Corrección: distinguir dos casos con mensajes distintos: "corregido por posición; dígito verificador válido" (riesgo bajo) y "dígito verificador no coincide" (riesgo alto). Mantener REVISAR en ambos, pero con textos distintos para que el usuario sepa cuál es cuál.

R2-5. Cantidad de páginas en TIFF multipágina
Un TIFF de 3 páginas muestra "1 página(s)" mientras el aviso dice "OCR aplicado a 3 página(s) TIFF". Mostrar el número real.

R2-6. PDF digital sin campos reconocibles
Hoy se envía a OCR y, si no hay OCR disponible, termina con error en lugar de "sin datos". Conservar el texto digital como respaldo y, si el OCR falla, devolver el resultado digital (vacío) con una advertencia clara.

MEJORAS SOLICITADAS POR EL USUARIO (bajo riesgo)

R2-7. Texto de estado seleccionable y copiable
Que el usuario pueda seleccionar el texto de resultados/avisos y copiarlo con Ctrl+C (por ejemplo con un campo de texto de solo lectura).
CONDICIÓN DE PRIVACIDAD: ese texto NUNCA debe incluir valores del documento (CURP, RFC, NSS, nombre, correo), solo etiquetas y avisos. Si se puede copiar con Ctrl+C, hacerlo por la misma rutina de copiado protegido (sin historial ni nube).

R2-8. Mostrar la ruta del archivo seleccionado
Mostrar la ruta completa junto al nombre del archivo, en un campo de solo lectura y seleccionable. Si es muy larga, acortarla por el centro y mostrar la completa al seleccionarla. Solo en pantalla; no registrarla en ningún archivo.

PRIORIDAD BAJA / OPCIONAL
R2-9. Verificación de integridad (SHA-256) de la carpeta ocr\ contra un manifiesto: sigue pendiente de la ronda 1 (opcional).

CRITERIOS DE ACEPTACIÓN
- Imagen 06 (texto de ~7 px): todos los campos obtenidos por OCR salen marcados REVISAR y aparece el aviso de baja resolución.
- Después de pulsar Copiar, los avisos del resultado siguen visibles.
- Un correo truncado no se presenta como confiable.
- Imagen de contraste ~1.9:1 muestra aviso de bajo contraste.
- Un TIFF de 3 páginas muestra "3 página(s)".
- El texto de estado se puede seleccionar y copiar y no contiene datos personales.
- La ruta del archivo se ve en pantalla.
- pruebas.py pasa completo y se mantiene la conducta offline y sin escritura en disco.