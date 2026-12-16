# Portal de documentos para RH (etapa 1)

Herramienta web para que candidatos y colaboradores suban sus documentos desde el celular, en lugar de mandarlos por WhatsApp. RH los revisa en un panel y todo se guarda en SQL Server, dentro de la empresa.

> **Estado:** etapa 1 terminada y probada **solo con datos ficticios**. Antes de usarla con personas reales hay que completar los pendientes de la sección [Antes de usar con datos reales](#antes-de-usar-con-datos-reales).

## Qué hace (etapa 1)

**Para el colaborador (desde su celular):**
1. Recibe por WhatsApp un **enlace personal** que funciona 7 días.
2. Lee y **acepta el aviso de privacidad**.
3. Captura **sus datos**: nombre, apellidos, CURP, RFC y NSS. La herramienta revisa el formato; por ejemplo, avisa si la CURP tiene un error de dedo.
4. Sube **6 documentos**: INE (frente y reverso), CURP, RFC, NSS, comprobante de domicilio y CV.
   - Se aceptan **PDF** y **Word (.docx)** de hasta **10 MB**. La INE solo se acepta en PDF o en fotos.
   - Si sube **fotos (JPG/PNG)**, se convierten a PDF. Las 2 fotos de la INE quedan juntas en una sola hoja.
   - Se rechazan ejecutables (aunque los renombren), Word con macros u objetos incrustados y PDF con contraseña o con programas.
5. Ve el estado de cada documento (en revisión, aprobado, rechazado y el motivo) y vuelve a subir los rechazados.

**Para RH (panel con usuario y contraseña):**
- Dar de alta al candidato (nombre, WhatsApp, correo y vacante) y obtener el mensaje listo para pegar en WhatsApp.
- Ver la lista con la situación de cada persona (por revisar, esperando documentos, completo, enlace vencido…).
- Ver y descargar cada documento, o el expediente completo en un ZIP.
- **Aprobar** o **rechazar con motivo**. Al rechazar, el sistema arma el mensaje de WhatsApp para avisarle al colaborador.
- **Extender** el enlace 7 días más, **generar uno nuevo** (el anterior deja de funcionar) o **desactivarlo**.
- Cuando todos los documentos están aprobados, el enlace **se cierra solo**.
- **Contratado:** se cierra el enlace y el expediente se guarda hasta que RH decida eliminarlo.
- **No contratado:** se cierra el enlace y se **borran** sus datos y documentos, previa confirmación. En la bitácora solo queda el número de expediente, quién lo borró y cuándo.
- Administrar usuarios de RH (todos con los mismos permisos), cambiar la contraseña y consultar la **bitácora** de movimientos.

**Queda para la etapa 2:** avisos por correo a RH y generación de documentos con plantillas de Word.

## Cómo protege la información

| Medida | En palabras simples |
|---|---|
| Enlace con un número aleatorio de 256 bits | Es como una llave con más combinaciones que granos de arena hay en la Tierra: no se puede adivinar. |
| En la base solo se guarda la "huella" del enlace | Aunque alguien copiara la base de datos, no podría reconstruir los enlaces. |
| El enlace se cambia por una cookie cifrada | Después de abrirlo, la dirección deja de mostrar el enlace (no queda en el historial). |
| Límite de intentos por minuto | Frena a quien quiera probar enlaces o contraseñas "a lo loco". |
| Contraseñas con PBKDF2 y bloqueo a los 5 intentos fallidos | Las contraseñas no se guardan, solo una versión "molida" imposible de revertir. |
| Revisión del contenido real de cada archivo | No importa cómo se llame el archivo: se revisa qué es en realidad. |
| Las fotos se recodifican | Se eliminan los datos ocultos de la foto (ubicación GPS, modelo del celular). |
| La base de datos no sale a internet | Solo la página web está expuesta, como la ventanilla de un banco; la bóveda queda adentro. |
| Opción de limitar el panel de RH a la red de la oficina | Desde fuera, el panel "no existe". |
| Páginas sin caché, protección contra solicitudes falsificadas, encabezados de seguridad | El navegador no guarda copias y otros sitios no pueden actuar en nombre de RH. |

## Estructura

```
portal-documentos-rh/
├── src/PortalRH.Web/          Aplicación (ASP.NET Core 10, Razor Pages, C#)
│   ├── Pages/Colaborador/      Pantalla del colaborador
│   ├── Pages/Rh/               Panel de RH
│   ├── Servicios/              Reglas: validaciones, archivos, enlaces, expedientes
│   ├── Datos/                  Tablas y migraciones de SQL Server
│   ├── Avisos/                 Texto del aviso de privacidad (REEMPLAZAR)
│   ├── appsettings.json        Configuración
│   └── web.config              Ajustes para IIS
├── tests/PortalRH.Tests/       Pruebas automáticas (xUnit)
├── tests/e2e/                  Prueba con navegador real (Playwright)
├── database/                   Scripts SQL para el área de sistemas
└── docs/INSTALACION_SISTEMAS.md  Guía paso a paso para instalar en Windows Server + IIS
```

## Configuración (`appsettings.json`, sección `Portal`)

| Clave | Para qué sirve | Valor inicial |
|---|---|---|
| `NombreEmpresa` | Nombre que ve el colaborador | "Nombre de la empresa" |
| `UrlPublica` | Dirección con la que se arman los enlaces (debe ser `https://`) | `https://documentos.suempresa.com` |
| `DiasVigenciaEnlace` | Días que dura un enlace | 7 |
| `TamanoMaximoArchivoMB` | Peso máximo por archivo | 10 |
| `RedesPermitidasPanelRH` | Redes desde las que se puede abrir el panel, p. ej. `["192.168.1.0/24"]`. Vacío = desde cualquier lugar | vacío |
| `CarpetaLlaves` | Carpeta para las llaves que cifran las cookies | vacío |
| `AvisoPrivacidad:Archivo` / `Version` / `Url` | Aviso de privacidad que se muestra y su versión | texto de ejemplo |
| `LimiteAccesosPorMinuto` | Intentos por minuto y por IP para abrir enlaces o entrar al panel | 20 |
| `LimiteColaboradorPor10Minutos` | Visitas y envíos del colaborador cada 10 minutos por IP | 80 |

La cadena de conexión va en `ConnectionStrings:PortalRH`. **No guardes contraseñas en el repositorio:** usa `appsettings.Production.json` (está excluido de git) o variables de entorno.

## Desarrollo y pruebas

Requisitos: .NET SDK 10 y un SQL Server (sirve el contenedor `mcr.microsoft.com/mssql/server:2025-latest`).

```bash
# Pruebas unitarias (no necesitan base de datos)
dotnet test

# Pruebas de integración: crean y borran bases temporales en ese SQL Server
export PORTALRH_PRUEBAS_SQL='Server=localhost,1433;User ID=sa;Password=...;Encrypt=True;TrustServerCertificate=True'
dotnet test

# Correr la aplicación en tu equipo
export ConnectionStrings__PortalRH='Server=localhost,1433;Database=PortalDocumentosRH_Dev;User ID=sa;Password=...;Encrypt=True;TrustServerCertificate=True'
cd src/PortalRH.Web
ASPNETCORE_ENVIRONMENT=Development dotnet run -- aplicar-migraciones
ASPNETCORE_ENVIRONMENT=Development dotnet run -- crear-usuario
ASPNETCORE_ENVIRONMENT=Development dotnet run --launch-profile http   # http://localhost:5273/rh
```

Si cambias las tablas: `dotnet ef migrations add NombreDelCambio -p src/PortalRH.Web -o Datos/Migraciones` y regenera el script con `dotnet ef migrations script --idempotent -p src/PortalRH.Web -o database/crear_o_actualizar_base.sql`.

Resultados de la última verificación (16/12/2026): **86 pruebas automáticas** aprobadas (72 unitarias y 14 de integración con SQL Server 2025) y **38 verificaciones** con navegador real, simulando un iPhone 13 y un Pixel 7.

## Antes de usar con datos reales

1. **Aviso de privacidad:** reemplazar `src/PortalRH.Web/Avisos/aviso-privacidad.txt` por el aviso oficial y cambiar `AvisoPrivacidad:Version`. Mientras diga "PENDIENTE", la aplicación lo advierte en su registro al arrancar.
2. **Sistemas:** confirmar el año y la **edición** de SQL Server. La edición Express tiene un límite de tamaño por base de datos; con 35 personas al mes y unos 6 MB por persona son ~2.5 GB al año.
3. **Sistemas:** confirmar que se puede publicar el sitio en el dominio propio con HTTPS (ver la guía de instalación).
4. Definir si el **panel de RH** debe abrirse solo desde la red de la oficina (recomendado).
5. Hacer una **prueba piloto** con 2 o 3 personas antes de dejar WhatsApp.
