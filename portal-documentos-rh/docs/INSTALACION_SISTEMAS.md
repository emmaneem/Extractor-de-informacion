# Guía de instalación para el área de sistemas

Destino: el **Windows Server** existente, con **IIS** y **SQL Server** (la base de datos solo funciona en la red interna). Costo de licencias: **$0 MXN**; todo lo necesario es gratuito o ya viene con Windows Server y SQL Server.

## Cómo queda armado

```
 Celular del colaborador ──HTTPS──►  IIS (documentos.suempresa.com)  ──red interna──►  SQL Server
 Equipo de RH ─────────────HTTPS──►  (puerto 443 publicado)                            (no sale a internet)
```

- Solo el sitio web queda publicado en internet. SQL Server sigue solo en la red interna.
- Si IIS y SQL Server están en el **mismo** servidor, se usa autenticación de Windows con la identidad del grupo de aplicaciones.
- Recomendación: si es posible, poner IIS en un servidor separado o en una DMZ, de modo que el servidor de la base de datos no quede expuesto. Esta decisión le toca a sistemas.

## 1. Preparar Windows Server

1. Activar el rol **Servidor web (IIS)** con la característica **Filtrado de solicitudes** (Request Filtering).
2. Instalar el **ASP.NET Core 10 Hosting Bundle** (gratuito, descarga oficial de Microsoft: dotnet.microsoft.com → .NET 10 → *Hosting Bundle*). Después, reiniciar IIS con `iisreset`.

## 2. Base de datos

1. Crear la base vacía `PortalDocumentosRH`.
2. Ejecutar `database/crear_o_actualizar_base.sql`, que crea el esquema `rh` y sus tablas. Este script también sirve para versiones futuras: aplica solo los cambios que falten.
3. Ejecutar `database/permisos_aplicacion.sql`, que da a la cuenta del sitio solo permisos de lectura y escritura en el esquema `rh`. Si SQL Server está en otro equipo, ajusta la cuenta dentro del script.
4. Recomendado:
   - Activar el **cifrado de la base (TDE)** o **BitLocker** en el disco donde están los datos y los respaldos.
   - Incluir la base en los **respaldos**. Los documentos viven dentro de la base (tabla `rh.DocumentosContenido`), así que el respaldo de la base incluye los documentos.
   - Al borrar un expediente, la información desaparece de la base, pero puede seguir en respaldos anteriores hasta que estos se reemplacen. Definan cuánto tiempo se conservan los respaldos.

## 3. Publicar la aplicación

En cualquier equipo con el **.NET SDK 10**:

```powershell
dotnet publish src/PortalRH.Web -c Release -r win-x64 --self-contained false -o publicar
```

Copiar la carpeta `publicar` (unos 30 MB) al servidor, por ejemplo a `C:\inetpub\PortalRH`. Para actualizar más adelante: detener el sitio, reemplazar los archivos (sin borrar `appsettings.Production.json` ni el aviso de privacidad), ejecutar `database/crear_o_actualizar_base.sql` y volver a iniciar el sitio.

## 4. Configurar

Crear `C:\inetpub\PortalRH\appsettings.Production.json` (este archivo no se sube al repositorio):

```json
{
  "ConnectionStrings": {
    "PortalRH": "Server=NOMBRE_SERVIDOR_SQL;Database=PortalDocumentosRH;Trusted_Connection=True;Encrypt=True;TrustServerCertificate=False"
  },
  "Portal": {
    "NombreEmpresa": "Nombre real de la empresa",
    "UrlPublica": "https://documentos.suempresa.com",
    "CarpetaLlaves": "C:\\PortalRH\\llaves",
    "RedesPermitidasPanelRH": [ "192.168.1.0/24" ],
    "AvisoPrivacidad": { "Version": "2026-12", "Url": "" }
  }
}
```

- `TrustServerCertificate=False` exige que SQL Server tenga un certificado válido. Si sistemas usa el certificado autofirmado de SQL Server dentro de la red interna, cambien el valor a `True`.
- `RedesPermitidasPanelRH`: pongan la red de la oficina. Así el panel de RH solo abre desde ahí, mientras la parte del colaborador sigue funcionando desde cualquier celular. Si se deja vacío, el panel abre desde cualquier lugar.
- `CarpetaLlaves`: creen la carpeta y den permiso de modificación a `IIS APPPOOL\PortalRH`. Ahí se guardan, cifradas, las llaves de las cookies; si se pierden, solo se cierran las sesiones abiertas.
- Reemplacen `Avisos\aviso-privacidad.txt` con el aviso de privacidad oficial.

## 5. Sitio en IIS

1. **Grupo de aplicaciones** `PortalRH`: versión de .NET CLR **"Sin código administrado"**, modo canalización **Integrado** y "Cargar perfil de usuario" = **Verdadero**.
2. **Sitio** `PortalRH`: ruta física `C:\inetpub\PortalRH`, grupo de aplicaciones `PortalRH`.
3. **Enlace HTTPS** (puerto 443) con el nombre `documentos.suempresa.com`.
4. **Certificado gratuito** de Let's Encrypt con *win-acme* (herramienta gratuita para IIS que lo renueva sola). Para validarlo hace falta abrir el puerto 80 o usar validación por DNS.
5. **DNS:** un registro A de `documentos.suempresa.com` hacia la IP pública, y en el firewall publicar **solo** el puerto 443 (y el 80 si lo pide win-acme).
6. El `web.config` incluido ya permite envíos de hasta 52 MB **solo** en `/colaborador` (hasta 5 fotos de 10 MB) y quita encabezados que revelan el servidor.

## 6. Primer usuario de RH

En una consola **como administrador**, dentro de `C:\inetpub\PortalRH`:

```powershell
$env:ASPNETCORE_ENVIRONMENT = "Production"
.\PortalRH.Web.exe crear-usuario
```

El comando pide usuario, nombre y contraseña (mínimo 12 caracteres). Ese usuario puede crear a los demás desde el panel, en **Usuarios**. La cuenta de Windows con la que se ejecuta el comando necesita permiso de escritura en la base.

## 7. Comprobar

1. Abrir `https://documentos.suempresa.com/rh` y entrar con el usuario.
2. Crear un candidato **de prueba con datos ficticios** y abrir su enlace desde un celular con datos móviles (fuera de la red de la oficina).
3. Subir un PDF y una foto y revisar que se vean en el panel.
4. Marcar el candidato de prueba como **No contratado** para borrarlo.

## Notas de operación

- **Registros de IIS:** la primera visita a cada enlace queda anotada en los registros de IIS con el enlace completo. El enlace caduca en 7 días, pero conviene limitar quién puede leer esos registros.
- **Antivirus:** mantener activo Microsoft Defender en el servidor. La aplicación revisa el formato de los archivos, pero no sustituye a un antivirus.
- **Actualizaciones:** aplicar las actualizaciones de seguridad de .NET 10 (llegan por Windows Update o reinstalando el Hosting Bundle). .NET 10 tiene soporte hasta noviembre de 2028.
- **Comandos disponibles:** `.\PortalRH.Web.exe ayuda`.
