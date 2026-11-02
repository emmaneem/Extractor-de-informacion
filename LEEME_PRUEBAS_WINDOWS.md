# Cómo probar Sistema Documental Portable v0.3.1 en Windows

Este paquete es un **prototipo para pruebas con datos ficticios**. No incluye un ejecutable final ni documentos personales. Las bibliotecas necesarias de Python vienen en la carpeta `wheels`, para que el paso de instalación de las pruebas no necesite internet.

La biblioteca `pypdf 6.20.1` permanece en esta entrega por decisión del propietario. La auditoría actual informó 14 alertas conocidas para esa versión. **Usa solo los documentos ficticios del paquete** hasta revisar la actualización y completar las pruebas físicas de Windows.

## Antes de empezar

1. Usa Windows 10 u 11 de 64 bits y Python 3.12 de 64 bits. El instalador oficial de Python debe incluir el lanzador `py`. Si ya instalaste Python 3.12 de 64 bits para las pruebas anteriores, úsalo.
2. Descomprime **toda** la carpeta del ZIP en una ubicación de tu elección. No ejecutes archivos directamente dentro del ZIP.
3. Para las pruebas de lectura de imágenes y PDF escaneados, hace falta Tesseract con los idiomas `spa` y `eng`. El programa puede usar una instalación estándar en `C:\Program Files\Tesseract-OCR\` o una carpeta `ocr` junto a `app.py` que contenga `tesseract.exe`, sus DLL, `tessdata\spa.traineddata`, `tessdata\eng.traineddata` y `tessdata\configs\tsv`. No copies un ejecutable OCR de origen desconocido.

## Pruebas automáticas

Haz doble clic en `PROBAR_EN_WINDOWS.cmd`. El script crea una carpeta local `.venv` para aislar las bibliotecas, comprueba la integridad SHA-256 de `wheels`, instala las versiones de `requirements.txt` desde esos archivos, ejecuta `pruebas.py` y después comprueba los documentos ficticios con `verificar_paquete.py`. No necesita permisos de administrador. Deja la ventana abierta para mostrar el resultado.

Resultado esperado en el entorno donde se preparó el paquete: **49 pruebas unitarias aprobadas** y **17 documentos comprobados**. La calidad del OCR puede variar con la versión y los idiomas de Tesseract. Si falla una prueba, toma una captura de la ventana sin mostrar documentos personales y comunica el nombre de la prueba o del archivo que falló.

Si Windows avisa que falta Python o `py`, instala Python 3.12 de 64 bits desde su proveedor oficial y vuelve a ejecutar el script. Si aparece un error de OCR o de idiomas, revisa el paso 3 antes de concluir que falla el programa.

## Revisión visual y manual

Después de las pruebas automáticas, abre `ABRIR_APP_WINDOWS.cmd`. Usa **solo** los archivos de `tests\fixtures\ronda2` y `tests\fixtures\generated`.

- Abre `06_captura_texto_diminuto_fondo_gris.png`: debe verse el aviso de baja resolución y todos los campos extraídos por OCR deben decir **REVISAR**. Compara los datos con la imagen: algunos pueden seguir siendo incorrectos.
- Abre `11_tiff_3_paginas.tif`: debe indicar **3 página(s)**.
- Pulsa **Copiar** en cualquier campo de prueba: el aviso del resultado debe seguir visible. Selecciona un fragmento del cuadro de avisos y pulsa `Ctrl+C`; debe copiarse sin incluir valores de los campos. Verifica el pegado con `Ctrl+V` y después comprueba `Win+V` y la sincronización del portapapeles según la configuración de tu Windows.
- Selecciona un archivo en una carpeta con ruta larga: la ruta se acorta por el centro; al entrar en el cuadro de la ruta se muestra completa y se puede seleccionar.
- Abre `contraste_bajo_ficticio.png`: debe mostrarse aviso de bajo contraste. El OCR puede omitir una CURP; esto confirma que el aviso es necesario.
- Abre `18_pdf_escaneado_12_paginas.pdf`, pulsa **Cancelar** durante el OCR y comprueba en el Administrador de tareas que `tesseract.exe` desaparece. Repite y usa **Salir** durante el proceso.

Las pruebas de historial de portapapeles, cierre, consumo de memoria y funcionamiento desde USB solo se pueden cerrar con tu computadora Windows. Este ZIP contiene código Python para probar; construir y validar el `.exe` portable es una fase separada.
