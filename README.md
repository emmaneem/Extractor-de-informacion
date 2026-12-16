# Sistema Documental Portable (prototipo 0.3.1)

> **Este repositorio contiene dos proyectos:**
> - **Sistema Documental Portable** (este documento): extractor local con OCR, en Python.
> - **Portal de documentos para RH** (carpeta [`portal-documentos-rh/`](portal-documentos-rh/README.md)): herramienta web en C# para que los colaboradores suban sus documentos desde el celular y RH los revise. Es independiente del extractor.

**Qué hace:** abre un documento individual PDF/JPG/PNG/TIFF/BMP, extrae automáticamente campos habituales mediante texto digital o OCR, permite corregirlos y ofrece botones `Copiar` que envían **solo el valor** al portapapeles para pegar en Word o formularios PDF. No hay conexión a internet ni cuenta de usuario.

## Avisos importantes
- **Es un prototipo para ensayos con datos ficticios, NO está validado para expedientes reales**. Los nombres en constancias SAT/IMSS/RENAPO varían en formato y el OCR comete errores. Revisa cada valor.
- No guarda intencionalmente documentos, resultados, ajustes ni historial en disco; usa memoria de proceso y abre los archivos elegidos en modo lectura. No genera Excel.
- **No ofrece garantía de cero rastros en Windows**: el diálogo de archivos puede registrar el archivo en listas de elementos recientes; además, cachés del sistema, antivirus, memoria virtual y software de terceros pueden almacenar información o metadatos. Al copiar, la app usa formatos documentados de Windows para solicitar que el contenido no entre al historial Win+V ni se sincronice a la nube. Esta protección debe verificarse manualmente en Windows 10/11 antes de usar datos reales.
- Nunca extraigas datos de documentos sin autorización. Para la prueba final verifica permisos del equipo anfitrión y políticas de privacidad.
- **Una marca REVISAR obliga a comprobar el dato contra el documento original.** Una dirección de correo con forma válida puede haber perdido un prefijo durante el OCR; por eso todo correo leído por OCR se marca REVISAR. Los campos de imágenes de baja resolución, bajo contraste o baja confianza OCR también se marcan REVISAR.

## Paquete de pruebas para Windows

El archivo `SistemaDocumentalPortable_v0.3.1_Pruebas_Windows.zip` incluye el código, 18 documentos ficticios, una imagen ficticia de bajo contraste, las bibliotecas de Python para Windows 64 bits y `PROBAR_EN_WINDOWS.cmd`. Consulta `LEEME_PRUEBAS_WINDOWS.md` antes de ejecutarlo. No contiene un `.exe` final ni Tesseract; las pruebas OCR requieren el Tesseract ya instalado o una carpeta `ocr` local con los idiomas español e inglés. El script instala las bibliotecas desde los archivos incluidos y no descarga paquetes.

## Ejecución de desarrollo (Windows 10/11 de 64 bits)
1. Se recomienda **Python 3.12 de 64 bits** en el PC de desarrollo; Python 3.11 también es compatible con el diseño actual.
2. Abre PowerShell en esta carpeta.
3. Crea un entorno aislado: `py -3.12 -m venv .venv`.
4. Instala desde ese mismo entorno: `.\.venv\Scripts\python.exe -m pip install -r requirements.txt`.
5. Ejecuta: `.\.venv\Scripts\python.exe app.py`.
6. Para OCR, incluye Tesseract en `ocr\tesseract.exe`, con sus DLL, `tessdata\spa.traineddata`, `tessdata\eng.traineddata` y `tessdata\configs\tsv`. En desarrollo también se admite la instalación estándar `Program Files\Tesseract-OCR`. La app no busca ejecutables por `PATH`.

Las dependencias de ejecución están fijadas a versiones exactas en `requirements.txt` para que una instalación nueva no cambie silenciosamente el comportamiento.

La interfaz v0.3 mantiene los avisos del resultado visibles al copiar un campo. El cuadro de avisos permite seleccionar texto y copiarlo con la rutina protegida de Windows. La ruta del archivo aparece abreviada si es larga y se muestra completa al seleccionarla. Solo los avisos generados por el programa se muestran en ese cuadro; los valores extraídos están en sus campos editables.

La revisión 0.3.1 comprueba la fecha completa de CURP y RFC: conserva un identificador con fecha imposible, pero lo marca **REVISAR**. En PDFs escaneados con páginas excepcionalmente grandes, reduce la resolución *antes* de crear la imagen, muestra un aviso y marca los campos obtenidos por OCR **REVISAR**. Los límites de 20 MB y 12 páginas no cambiaron.

## Empaquetado portable (compilar en Windows)
Todos los pasos deben usar el Python del `.venv`, no el Python global:

1. `.\.venv\Scripts\python.exe -m pip install pyinstaller==6.22.3`
2. `.\.venv\Scripts\python.exe -m PyInstaller --noconfirm --clean --windowed --onedir --noupx --name SistemaDocumental --collect-all pypdfium2 --collect-all PIL app.py`
3. Copia `dist\SistemaDocumental\` completa a la USB. Para OCR, coloca dentro `dist\SistemaDocumental\ocr\` el ejecutable Tesseract, DLL, los idiomas `spa` y `eng` y la configuración `tessdata\configs\tsv`.
4. Ejecuta `SistemaDocumental.exe` desde esa carpeta. La laptop destino no necesita Python.
5. Antes de datos reales, prueba OCR, botón Cancelar y Win+V con documentos ficticios.

`--noupx` se usa para evitar compresión UPX y reducir una fuente habitual de falsos positivos de antivirus. PyInstaller es una herramienta de construcción, no una dependencia necesaria en la laptop final.

### Auditoría de dependencias
`pip-audit` es solo una herramienta de desarrollo; no se incluye en la aplicación. Para revisar las versiones instaladas: `.\.venv\Scripts\python.exe -m pip install pip-audit` y después `.\.venv\Scripts\python.exe -m pip_audit -r requirements.txt`.

**Nota técnica:** el programa mantiene el orden original de las páginas. Cada página se evalúa por separado: si el texto digital contiene campos reconocibles se usa directamente; si no, se intenta OCR. El OCR muestra progreso por página, puede cancelarse y tiene un límite total por documento. Tesseract se ejecuta como proceso controlado y se termina cuando se cancela o se agota el tiempo.

## Validación incorporada en Fase 1
- CURP: corrige confusiones OCR solo en posiciones con tipo fijo (letra/dígito) y comprueba el dígito verificador. Si hay corrección o falla la comprobación, conserva el valor pero lo marca **REVISAR**.
- Si se corrigió una CURP y su dígito verificador coincide, el aviso lo indica expresamente; aun así se mantiene **REVISAR**. Si no coincide, el aviso describe el riesgo mayor.
- RFC: corrige confusiones OCR en los seis dígitos de fecha y comprueba estructura/fecha. La validación completa del dígito verificador queda pendiente.
- NSS: convierte confusiones OCR típicas a dígitos cuando el candidato está junto a una etiqueta de seguridad social; cualquier corrección se marca **REVISAR**.
- Los datos marcados **REVISAR** siguen siendo editables y copiables, pero nunca se presentan como lectura confiable.

## Robustez incorporada en Fase 2
- Etiquetas: tolera comillas, guiones y errores comunes como `APELL1DO`.
- Nombres: las palabras de exclusión se comparan completas; nombres como `JUAN CLAVEL` y `ANA JOHNSSON` ya no se descartan por contener fragmentos parecidos a `CLAVE` o `NSS`.
- Coincidencias múltiples: si encuentra varias CURP, RFC, NSS o correos distintos, avisa y prioriza el valor más cercano a su etiqueta.
- PDFs mixtos: conserva el orden de páginas y decide página por página si basta el texto digital o necesita OCR.
- Si una página PDF tiene texto digital pero falla su OCR, se conserva ese texto como respaldo y se advierte al usuario. La cancelación y los tiempos agotados siguen deteniendo el proceso.
- Interfaz: el trabajo pesado corre fuera del hilo gráfico; una cola entrega los resultados a Tkinter. Hay progreso y botón **Cancelar**.
- Errores: distingue OCR ausente, idiomas faltantes, tiempo agotado y fallos de lectura sin mostrar rutas internas.

## Controles incorporados en Fase 3
- Si existen CURP y RFC de persona física, compara sus primeros 10 caracteres y marca ambos **REVISAR** si no coinciden.
- El NSS de 11 dígitos se comprueba con un dígito verificador Mod-10/Luhn; una falla no borra el valor, sino que lo marca **REVISAR**.
- Las expresiones regulares solo analizan una cantidad acotada de texto para evitar documentos anómalos que consuman CPU en exceso.
- El README advierte explícitamente que el selector de archivos de Windows puede dejar referencias en “Recientes”.

## Riesgos y trabajo futuro
- Comprobar y mejorar reglas de extracción para los diseños reales de cada tipo de constancia (solo documentos autorizados y anonimizados).
- Completar la validación oficial del RFC y ampliar las referencias cruzadas con más formatos reales anonimizados.
- Añadir vista previa de la página y resaltado de la fuente del campo, controles de confianza y pruebas de regresión.
- Auditar procesos, rutas temporales y salida de red con herramientas de seguridad en Windows.
- Firmar el ejecutable si se distribuye formalmente, y revisar alertas de antivirus.
- El aviso de bajo contraste es una medida preventiva, no una garantía de lectura. Una comparación con imagen ficticia de aproximadamente 2:1 mostró que el OCR puede omitir un identificador incluso después del realce automático. La integridad SHA-256 de una futura carpeta `ocr` portable sigue siendo opcional y no está implementada.
