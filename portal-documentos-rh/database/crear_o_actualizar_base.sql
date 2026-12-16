IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216051822_Inicial'
)
BEGIN
    IF SCHEMA_ID(N'rh') IS NULL EXEC(N'CREATE SCHEMA [rh];');
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216051822_Inicial'
)
BEGIN
    CREATE TABLE [rh].[Bitacora] (
        [Id] bigint NOT NULL IDENTITY,
        [FechaUtc] datetime2 NOT NULL,
        [UsuarioRHId] int NULL,
        [UsuarioRH] nvarchar(50) NULL,
        [Accion] nvarchar(60) NOT NULL,
        [CandidatoId] int NULL,
        [Detalle] nvarchar(500) NULL,
        [Ip] varchar(45) NULL,
        CONSTRAINT [PK_Bitacora] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216051822_Inicial'
)
BEGIN
    CREATE TABLE [rh].[Candidatos] (
        [Id] int NOT NULL IDENTITY,
        [NombreCompleto] nvarchar(150) NOT NULL,
        [WhatsApp] varchar(15) NOT NULL,
        [Correo] nvarchar(254) NOT NULL,
        [Vacante] nvarchar(150) NOT NULL,
        [Estado] int NOT NULL,
        [TokenHash] binary(32) NOT NULL,
        [EnlaceVenceUtc] datetime2 NOT NULL,
        [EnlaceActivo] bit NOT NULL,
        [AvisoAceptadoUtc] datetime2 NULL,
        [AvisoVersion] nvarchar(50) NULL,
        [Nombres] nvarchar(80) NULL,
        [ApellidoPaterno] nvarchar(80) NULL,
        [ApellidoMaterno] nvarchar(80) NULL,
        [Curp] char(18) NULL,
        [Rfc] nchar(13) NULL,
        [Nss] char(11) NULL,
        [DatosCapturadosUtc] datetime2 NULL,
        [CreadoUtc] datetime2 NOT NULL,
        [CreadoPorId] int NULL,
        [ActualizadoUtc] datetime2 NOT NULL,
        CONSTRAINT [PK_Candidatos] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216051822_Inicial'
)
BEGIN
    CREATE TABLE [rh].[UsuariosRH] (
        [Id] int NOT NULL IDENTITY,
        [Usuario] nvarchar(50) NOT NULL,
        [Nombre] nvarchar(100) NOT NULL,
        [HashContrasena] varchar(200) NOT NULL,
        [SelloSeguridad] varchar(36) NOT NULL,
        [Activo] bit NOT NULL,
        [IntentosFallidos] int NOT NULL,
        [BloqueadoHastaUtc] datetime2 NULL,
        [CreadoUtc] datetime2 NOT NULL,
        [UltimoAccesoUtc] datetime2 NULL,
        CONSTRAINT [PK_UsuariosRH] PRIMARY KEY ([Id])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216051822_Inicial'
)
BEGIN
    CREATE TABLE [rh].[Documentos] (
        [Id] int NOT NULL IDENTITY,
        [CandidatoId] int NOT NULL,
        [Tipo] int NOT NULL,
        [NombreOriginal] nvarchar(255) NOT NULL,
        [TipoContenido] varchar(100) NOT NULL,
        [Extension] varchar(10) NOT NULL,
        [TamanoBytes] bigint NOT NULL,
        [Sha256] char(64) NOT NULL,
        [ConvertidoDeImagen] bit NOT NULL,
        [Estado] int NOT NULL,
        [MotivoRechazo] nvarchar(500) NULL,
        [SubidoUtc] datetime2 NOT NULL,
        [RevisadoUtc] datetime2 NULL,
        [RevisadoPorId] int NULL,
        CONSTRAINT [PK_Documentos] PRIMARY KEY ([Id]),
        CONSTRAINT [FK_Documentos_Candidatos_CandidatoId] FOREIGN KEY ([CandidatoId]) REFERENCES [rh].[Candidatos] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216051822_Inicial'
)
BEGIN
    CREATE TABLE [rh].[DocumentosContenido] (
        [DocumentoId] int NOT NULL,
        [Datos] varbinary(max) NOT NULL,
        CONSTRAINT [PK_DocumentosContenido] PRIMARY KEY ([DocumentoId]),
        CONSTRAINT [FK_DocumentosContenido_Documentos_DocumentoId] FOREIGN KEY ([DocumentoId]) REFERENCES [rh].[Documentos] ([Id]) ON DELETE CASCADE
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216051822_Inicial'
)
BEGIN
    CREATE INDEX [IX_Bitacora_CandidatoId] ON [rh].[Bitacora] ([CandidatoId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216051822_Inicial'
)
BEGIN
    CREATE INDEX [IX_Bitacora_FechaUtc] ON [rh].[Bitacora] ([FechaUtc]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216051822_Inicial'
)
BEGIN
    CREATE INDEX [IX_Candidatos_Estado] ON [rh].[Candidatos] ([Estado]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216051822_Inicial'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Candidatos_TokenHash] ON [rh].[Candidatos] ([TokenHash]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216051822_Inicial'
)
BEGIN
    CREATE UNIQUE INDEX [IX_Documentos_CandidatoId_Tipo] ON [rh].[Documentos] ([CandidatoId], [Tipo]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216051822_Inicial'
)
BEGIN
    CREATE UNIQUE INDEX [IX_UsuariosRH_Usuario] ON [rh].[UsuariosRH] ([Usuario]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261216051822_Inicial'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261216051822_Inicial', N'10.0.16');
END;

COMMIT;
GO

