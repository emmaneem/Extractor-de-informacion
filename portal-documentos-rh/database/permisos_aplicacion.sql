/*
  Permisos mínimos para la cuenta con la que corre el portal en IIS.
  Ejecutar DESPUÉS de crear_o_actualizar_base.sql, con un usuario administrador.

  Si SQL Server está en el MISMO servidor que IIS, la cuenta es la del grupo de
  aplicaciones: IIS APPPOOL\PortalRH.
  Si está en OTRO servidor, sistemas debe elegir la cuenta (por ejemplo, la cuenta
  del equipo DOMINIO\SERVIDORWEB$ o un inicio de sesión de SQL) y cambiarla abajo.
*/

USE [PortalDocumentosRH];
GO

IF NOT EXISTS (SELECT 1 FROM sys.server_principals WHERE name = N'IIS APPPOOL\PortalRH')
    CREATE LOGIN [IIS APPPOOL\PortalRH] FROM WINDOWS;
GO

IF NOT EXISTS (SELECT 1 FROM sys.database_principals WHERE name = N'IIS APPPOOL\PortalRH')
    CREATE USER [IIS APPPOOL\PortalRH] FOR LOGIN [IIS APPPOOL\PortalRH];
GO

-- Solo leer y escribir datos en las tablas del portal. No puede crear ni borrar tablas.
GRANT SELECT, INSERT, UPDATE, DELETE ON SCHEMA::[rh] TO [IIS APPPOOL\PortalRH];
GO
