# Resultados de pruebas de v0.3

Las comprobaciones de esta versión se ejecutaron en Linux con Python 3.12, Tesseract 5.5.0 y datos ficticios. Para las pruebas finales se preparó una carpeta temporal con `eng`, `spa` y `configs/tsv` de Tesseract; sus resultados no sustituyen la prueba en Windows. También se comprobó que la falta de idioma o de configuración TSV produce un error visible en lugar de un resultado vacío.

- `python pruebas.py`: 45 pruebas ejecutadas y aprobadas.
- `python verificar_paquete.py`: 17 archivos comprobados y aprobados; el archivo 18 está reservado para probar manualmente Cancelar y Salir.
- Imagen 06: los campos que sí se extrajeron quedaron marcados **REVISAR**; el apellido y el correo aún pueden leerse mal en esta imagen extrema. Se muestra aviso de baja resolución.
- TIFF 11: se informa que tiene 3 páginas.
- Imagen ficticia de bajo contraste: se muestra aviso y los campos extraídos quedan **REVISAR**. El OCR de este equipo no logró extraer la CURP completa de esa imagen, por lo que el aviso no debe interpretarse como corrección del OCR.
- Se simuló la ausencia de OCR en un PDF con texto digital: se conservó el texto y se avisó. La cancelación conserva su comportamiento de interrupción. También se canceló una ejecución OCR real del PDF ficticio de 12 páginas en Linux: se obtuvo `ProcessingCancelled` y no quedó un proceso Tesseract activo.
- `pip-audit -r requirements.txt`: no informó vulnerabilidades conocidas para las versiones fijadas en la fecha de esta revisión.

Las funciones gráficas, `Win+V`, ejecución en Windows, portabilidad desde USB y empaquetado `.exe` **no se pudieron validar aquí**. El paquete incluye una guía para esas comprobaciones.
