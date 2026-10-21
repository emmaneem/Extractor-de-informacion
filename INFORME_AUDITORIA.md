# Informe de auditoría aplicada — prototipo 0.2

## Resultado automatizado
- `pruebas.py`: **30/30 pruebas aprobadas**.
- `py_compile`: `extractor.py`, `app.py` y `pruebas.py` compilan sin errores de sintaxis.
- Las pruebas usan datos inventados.
- El código de la aplicación no importa clientes de red (`requests`, `urllib`, `socket`, `http.client`).
- La aplicación no implementa escritura de documentos, resultados o historial en disco.

## Fase 1
- Normalización posicional de errores OCR O/0, S/5, I/1, B/8 y Z/2 en CURP/RFC/NSS.
- Dígito verificador de CURP y marcado `REVISAR`.
- OCR aproximadamente a 300 DPI para páginas escaneadas, ampliación controlada de imágenes pequeñas, autocontraste, recorte conservador de fondo oscuro, segundo PSM y confianza TSV.
- Advertencia de texto de baja resolución.
- Portapapeles Windows con formatos para excluir historial y sincronización.
- Tesseract solo por ruta absoluta conocida; no se ejecuta desde PATH/CWD.
- Formatos internos de imagen restringidos; límite de píxeles; TIFF multipágina máximo 12.

## Fase 2
- Etiquetas tolerantes a comillas/símbolos y `APELL1DO`.
- STOP_WORDS por palabra completa: `JUAN CLAVEL` y `ANA JOHNSSON` pasan.
- Múltiples CURP/RFC/NSS/correos: advertencia y prioridad por cercanía a etiqueta.
- Orden de páginas preservado y decisión de OCR por página.
- Cola entre hilo de trabajo y Tkinter; progreso y cancelación.
- Tesseract termina por cancelación o tiempo máximo.
- Mensajes de error amigables.
- Dependencias fijadas en `requirements.txt`; empaquetado documentado usando `.venv` y `--noupx`.

## Fase 3
- Coherencia CURP/RFC en primeros 10 caracteres para RFC de persona física.
- Verificador NSS Mod-10/Luhn.
- Límite de texto sometido a regex.
- Advertencia sobre rastros de “Recientes” de Windows.

## Pruebas manuales pendientes en Windows
1. Confirmar que el valor copiado **no aparece en Win+V** y sigue pegándose correctamente en Word/PDF.
2. Probar Cancelar durante un OCR real y confirmar que `tesseract.exe` desaparece del Administrador de tareas.
3. Probar ausencia de `ocr\tesseract.exe`: debe mostrar un mensaje amable y no ejecutar un binario desde PATH.
4. Construir `SistemaDocumental.exe` desde el `.venv` y probar la carpeta portable desde USB en Windows 10 y Windows 11.
5. Ejecutar `pip-audit` en la PC de desarrollo. En el entorno donde se realizó esta revisión no se pudo descargar `pip-audit` por falta de acceso de red de `pip`.
6. Hacer pruebas únicamente con documentos ficticios hasta completar las comprobaciones anteriores.

## Observación
La protección de portapapeles está implementada según los formatos registrados por Windows, pero el criterio de aceptación “no aparece en Win+V” solo puede cerrarse con una prueba real en Windows.
