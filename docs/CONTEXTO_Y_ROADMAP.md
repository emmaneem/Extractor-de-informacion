# Contexto y hoja de ruta

## Objetivo

Sistema Documental Portable busca leer documentos administrativos, extraer y validar datos, y apoyar tareas de oficina. La primera versión debe funcionar localmente, sin conexión, sin telemetría y sin guardar documentos ni resultados personales. El usuario revisa los campos y copia valores individuales para pegarlos manualmente en Word o PDF.

## Etapa actual: extractor manual

El prototipo 0.2 usa Python, Tkinter, pypdf, pypdfium2, Pillow y Tesseract. Trata un documento a la vez: PDFs digitales o escaneados e imágenes JPEG, PNG, TIFF y BMP. Los campos objetivo son nombres, apellidos, CURP, RFC, NSS y correo. Debe marcar datos dudosos para revisión humana. La meta de distribución es una carpeta portable de Windows 10/11 de 64 bits con un `.exe` construido mediante PyInstaller `--onedir` y OCR incluido.

Las restricciones de diseño son privacidad, bajo consumo de recursos, ausencia de GPU obligatoria y uso sin servicios de pago. Las pruebas automatizadas deben emplear datos ficticios. Ninguna coincidencia con una expresión regular demuestra por sí sola la identidad o autenticidad de un documento.

## Etapas posteriores, aún fuera de alcance

1. **Asistente documental:** rellenar plantillas DOCX estructuradas o formularios PDF editables, con revisión y autorización antes de guardar.
2. **Flujo documental:** expedientes, carpetas y lotes autorizados, con almacenamiento persistente y controles de seguridad apropiados.
3. **Automatización supervisada:** reglas, métricas, niveles de confianza y detención ante anomalías para revisión humana. La IA sería opcional y requeriría justificación de costo, privacidad y precisión.

Cada etapa debe ser utilizable por sí sola. Las versiones funcionales anteriores deben poder conservarse mientras avanza el proyecto.

## Historial recibido

El proyecto comenzó como v0.1. Se recibió un ZIP llamado `SistemaDocumentalPortable_v0.2_auditoria.zip` con el prototipo v0.2, su README, pruebas y un informe de auditoría previo. Este repositorio conserva esos archivos fuente y un diagnóstico independiente fechado; el informe previo describe trabajo informado y no sustituye la verificación actual.
