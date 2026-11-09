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
CREATE TABLE [AspNetRoles] (
    [Id] int NOT NULL IDENTITY,
    [Name] nvarchar(256) NULL,
    [NormalizedName] nvarchar(256) NULL,
    [ConcurrencyStamp] nvarchar(max) NULL,
    CONSTRAINT [PK_AspNetRoles] PRIMARY KEY ([Id])
);

CREATE TABLE [AspNetUsers] (
    [Id] int NOT NULL IDENTITY,
    [Nombre] varchar(max) NOT NULL,
    [Activo] bit NOT NULL,
    [UserName] nvarchar(256) NULL,
    [NormalizedUserName] nvarchar(256) NULL,
    [Email] nvarchar(256) NOT NULL,
    [NormalizedEmail] nvarchar(256) NOT NULL,
    [EmailConfirmed] bit NOT NULL,
    [PasswordHash] nvarchar(max) NOT NULL,
    [SecurityStamp] nvarchar(max) NULL,
    [ConcurrencyStamp] nvarchar(max) NULL,
    [PhoneNumber] nvarchar(max) NULL,
    [PhoneNumberConfirmed] bit NOT NULL,
    [TwoFactorEnabled] bit NOT NULL,
    [LockoutEnd] datetimeoffset NULL,
    [LockoutEnabled] bit NOT NULL,
    [AccessFailedCount] int NOT NULL,
    CONSTRAINT [PK_AspNetUsers] PRIMARY KEY ([Id])
);

CREATE TABLE [CodigosOBD] (
    [Id] int NOT NULL IDENTITY,
    [Codigo] varchar(5) NOT NULL,
    [Descripcion] varchar(max) NOT NULL,
    [Sistema] varchar(max) NOT NULL,
    [CausasProbables] varchar(max) NOT NULL,
    [Gravedad] varchar(10) NOT NULL,
    [Activo] bit NOT NULL,
    CONSTRAINT [PK_CodigosOBD] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_CodigosOBD_Gravedad] CHECK ([Gravedad] IN (N'Baja', N'Media', N'Alta'))
);

CREATE TABLE [Configuraciones] (
    [Clave] varchar(450) NOT NULL,
    [Valor] varchar(max) NOT NULL,
    [Descripcion] varchar(max) NULL,
    CONSTRAINT [PK_Configuraciones] PRIMARY KEY ([Clave])
);

CREATE TABLE [TiposServicio] (
    [Id] int NOT NULL IDENTITY,
    [Nombre] varchar(150) NOT NULL,
    [Categoria] varchar(20) NOT NULL,
    [PrecioBase] decimal(12,2) NOT NULL,
    [IntervaloKm] int NULL,
    [IntervaloMeses] int NULL,
    [Activo] bit NOT NULL,
    CONSTRAINT [PK_TiposServicio] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_TiposServicio_Categoria] CHECK ([Categoria] IN (N'Preventivo', N'Correctivo')),
    CONSTRAINT [CK_TiposServicio_IntervaloKm] CHECK ([IntervaloKm] IS NULL OR [IntervaloKm] > 0),
    CONSTRAINT [CK_TiposServicio_IntervaloMeses] CHECK ([IntervaloMeses] IS NULL OR [IntervaloMeses] > 0),
    CONSTRAINT [CK_TiposServicio_IntervaloPreventivo] CHECK ([Categoria] <> N'Preventivo' OR [IntervaloKm] IS NOT NULL OR [IntervaloMeses] IS NOT NULL),
    CONSTRAINT [CK_TiposServicio_PrecioBase] CHECK ([PrecioBase] >= 0)
);

CREATE TABLE [AspNetRoleClaims] (
    [Id] int NOT NULL IDENTITY,
    [RoleId] int NOT NULL,
    [ClaimType] nvarchar(max) NULL,
    [ClaimValue] nvarchar(max) NULL,
    CONSTRAINT [PK_AspNetRoleClaims] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_AspNetRoleClaims_AspNetRoles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [AspNetRoles] ([Id]) ON DELETE CASCADE
);

CREATE TABLE [AspNetUserClaims] (
    [Id] int NOT NULL IDENTITY,
    [UserId] int NOT NULL,
    [ClaimType] nvarchar(max) NULL,
    [ClaimValue] nvarchar(max) NULL,
    CONSTRAINT [PK_AspNetUserClaims] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_AspNetUserClaims_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
);

CREATE TABLE [AspNetUserLogins] (
    [LoginProvider] nvarchar(128) NOT NULL,
    [ProviderKey] nvarchar(128) NOT NULL,
    [ProviderDisplayName] nvarchar(max) NULL,
    [UserId] int NOT NULL,
    CONSTRAINT [PK_AspNetUserLogins] PRIMARY KEY ([LoginProvider], [ProviderKey]),
    CONSTRAINT [FK_AspNetUserLogins_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
);

CREATE TABLE [AspNetUserRoles] (
    [UserId] int NOT NULL,
    [RoleId] int NOT NULL,
    CONSTRAINT [PK_AspNetUserRoles] PRIMARY KEY ([UserId], [RoleId]),
    CONSTRAINT [FK_AspNetUserRoles_AspNetRoles_RoleId] FOREIGN KEY ([RoleId]) REFERENCES [AspNetRoles] ([Id]) ON DELETE CASCADE,
    CONSTRAINT [FK_AspNetUserRoles_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
);

CREATE TABLE [AspNetUserTokens] (
    [UserId] int NOT NULL,
    [LoginProvider] nvarchar(128) NOT NULL,
    [Name] nvarchar(128) NOT NULL,
    [Value] nvarchar(max) NULL,
    CONSTRAINT [PK_AspNetUserTokens] PRIMARY KEY ([UserId], [LoginProvider], [Name]),
    CONSTRAINT [FK_AspNetUserTokens_AspNetUsers_UserId] FOREIGN KEY ([UserId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE CASCADE
);

CREATE TABLE [Bitacoras] (
    [Id] int NOT NULL IDENTITY,
    [UsuarioId] int NOT NULL,
    [Accion] varchar(max) NOT NULL,
    [Entidad] varchar(max) NOT NULL,
    [EntidadId] int NOT NULL,
    [Detalle] varchar(max) NULL,
    [Fecha] datetime2 NOT NULL,
    CONSTRAINT [PK_Bitacoras] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Bitacoras_AspNetUsers_UsuarioId] FOREIGN KEY ([UsuarioId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE NO ACTION
);

CREATE TABLE [Clientes] (
    [Id] int NOT NULL IDENTITY,
    [Identificacion] varchar(30) NOT NULL,
    [Nombre] varchar(max) NOT NULL,
    [Telefono] varchar(max) NOT NULL,
    [Correo] varchar(max) NOT NULL,
    [Direccion] varchar(max) NULL,
    [Activo] bit NOT NULL,
    [UsuarioId] int NULL,
    CONSTRAINT [PK_Clientes] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_Clientes_AspNetUsers_UsuarioId] FOREIGN KEY ([UsuarioId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE NO ACTION
);

CREATE TABLE [Vehiculos] (
    [Id] int NOT NULL IDENTITY,
    [Placa] varchar(20) NOT NULL,
    [Marca] varchar(max) NOT NULL,
    [Modelo] varchar(max) NOT NULL,
    [Anio] int NOT NULL,
    [Color] varchar(max) NOT NULL,
    [Combustible] varchar(max) NOT NULL,
    [Vin] varchar(max) NULL,
    [KilometrajeActual] int NOT NULL,
    [ClienteId] int NOT NULL,
    [Activo] bit NOT NULL,
    CONSTRAINT [PK_Vehiculos] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_Vehiculos_KilometrajeActual] CHECK ([KilometrajeActual] >= 0),
    CONSTRAINT [FK_Vehiculos_Clientes_ClienteId] FOREIGN KEY ([ClienteId]) REFERENCES [Clientes] ([Id]) ON DELETE NO ACTION
);

CREATE TABLE [AlertasMantenimiento] (
    [Id] int NOT NULL IDENTITY,
    [VehiculoId] int NOT NULL,
    [TipoServicioId] int NOT NULL,
    [Estado] varchar(20) NOT NULL,
    [KmVencimiento] int NULL,
    [FechaVencimiento] datetime2 NULL,
    [FechaCalculo] datetime2 NOT NULL,
    CONSTRAINT [PK_AlertasMantenimiento] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_AlertasMantenimiento_Estado] CHECK ([Estado] IN (N'Próximo', N'Vencido', N'Cerrada')),
    CONSTRAINT [FK_AlertasMantenimiento_TiposServicio_TipoServicioId] FOREIGN KEY ([TipoServicioId]) REFERENCES [TiposServicio] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_AlertasMantenimiento_Vehiculos_VehiculoId] FOREIGN KEY ([VehiculoId]) REFERENCES [Vehiculos] ([Id]) ON DELETE NO ACTION
);

CREATE TABLE [OrdenesTrabajo] (
    [Id] int NOT NULL IDENTITY,
    [Numero] varchar(20) NOT NULL,
    [VehiculoId] int NOT NULL,
    [ClienteId] int NOT NULL,
    [MecanicoId] int NULL,
    [CreadaPorId] int NOT NULL,
    [Estado] varchar(30) NOT NULL,
    [KmIngreso] int NOT NULL,
    [Motivo] varchar(500) NOT NULL,
    [ObservacionesDiagnostico] varchar(max) NULL,
    [MotivoCancelacion] varchar(max) NULL,
    [FechaCreacion] datetime2 NOT NULL,
    [FechaEntrega] datetime2 NULL,
    CONSTRAINT [PK_OrdenesTrabajo] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_OrdenesTrabajo_Estado] CHECK ([Estado] IN (N'Recibida', N'En diagnóstico', N'En reparación', N'Lista para entrega', N'Entregada', N'Cancelada')),
    CONSTRAINT [CK_OrdenesTrabajo_KmIngreso] CHECK ([KmIngreso] >= 0),
    CONSTRAINT [FK_OrdenesTrabajo_AspNetUsers_CreadaPorId] FOREIGN KEY ([CreadaPorId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_OrdenesTrabajo_AspNetUsers_MecanicoId] FOREIGN KEY ([MecanicoId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_OrdenesTrabajo_Clientes_ClienteId] FOREIGN KEY ([ClienteId]) REFERENCES [Clientes] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_OrdenesTrabajo_Vehiculos_VehiculoId] FOREIGN KEY ([VehiculoId]) REFERENCES [Vehiculos] ([Id]) ON DELETE NO ACTION
);

CREATE TABLE [Facturas] (
    [Id] int NOT NULL IDENTITY,
    [Numero] varchar(20) NOT NULL,
    [OrdenId] int NOT NULL,
    [ClienteId] int NOT NULL,
    [FechaEmision] datetime2 NOT NULL,
    [Subtotal] decimal(12,2) NOT NULL,
    [PorcentajeIva] decimal(12,2) NOT NULL,
    [MontoIva] decimal(12,2) NOT NULL,
    [Total] decimal(12,2) NOT NULL,
    [Estado] varchar(20) NOT NULL,
    [MotivoAnulacion] varchar(max) NULL,
    [EmitidaPorId] int NOT NULL,
    CONSTRAINT [PK_Facturas] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_Facturas_Estado] CHECK ([Estado] IN (N'Pendiente', N'Pagada', N'Anulada')),
    CONSTRAINT [FK_Facturas_AspNetUsers_EmitidaPorId] FOREIGN KEY ([EmitidaPorId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_Facturas_Clientes_ClienteId] FOREIGN KEY ([ClienteId]) REFERENCES [Clientes] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_Facturas_OrdenesTrabajo_OrdenId] FOREIGN KEY ([OrdenId]) REFERENCES [OrdenesTrabajo] ([Id]) ON DELETE NO ACTION
);

CREATE TABLE [OrdenesCodigosOBD] (
    [OrdenId] int NOT NULL,
    [CodigoObdId] int NOT NULL,
    CONSTRAINT [PK_OrdenesCodigosOBD] PRIMARY KEY ([OrdenId], [CodigoObdId]),
    CONSTRAINT [FK_OrdenesCodigosOBD_CodigosOBD_CodigoObdId] FOREIGN KEY ([CodigoObdId]) REFERENCES [CodigosOBD] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_OrdenesCodigosOBD_OrdenesTrabajo_OrdenId] FOREIGN KEY ([OrdenId]) REFERENCES [OrdenesTrabajo] ([Id]) ON DELETE NO ACTION
);

CREATE TABLE [OrdenesDetalle] (
    [Id] int NOT NULL IDENTITY,
    [OrdenId] int NOT NULL,
    [Tipo] varchar(20) NOT NULL,
    [TipoServicioId] int NULL,
    [Descripcion] varchar(max) NOT NULL,
    [Cantidad] decimal(12,2) NOT NULL,
    [PrecioUnitario] decimal(12,2) NOT NULL,
    CONSTRAINT [PK_OrdenesDetalle] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_OrdenesDetalle_Cantidad] CHECK ([Cantidad] > 0),
    CONSTRAINT [CK_OrdenesDetalle_PrecioUnitario] CHECK ([PrecioUnitario] >= 0),
    CONSTRAINT [CK_OrdenesDetalle_Tipo] CHECK ([Tipo] IN (N'Servicio', N'Repuesto')),
    CONSTRAINT [FK_OrdenesDetalle_OrdenesTrabajo_OrdenId] FOREIGN KEY ([OrdenId]) REFERENCES [OrdenesTrabajo] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_OrdenesDetalle_TiposServicio_TipoServicioId] FOREIGN KEY ([TipoServicioId]) REFERENCES [TiposServicio] ([Id]) ON DELETE NO ACTION
);

CREATE TABLE [EnviosCorreo] (
    [Id] int NOT NULL IDENTITY,
    [FacturaId] int NOT NULL,
    [Destino] varchar(max) NOT NULL,
    [Estado] varchar(20) NOT NULL,
    [Intentos] int NOT NULL,
    [DetalleError] varchar(max) NULL,
    [FechaUltimoIntento] datetime2 NULL,
    [CreadoEn] datetime2 NOT NULL,
    CONSTRAINT [PK_EnviosCorreo] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_EnviosCorreo_Estado] CHECK ([Estado] IN (N'Pendiente', N'Enviado', N'Fallido')),
    CONSTRAINT [CK_EnviosCorreo_Intentos] CHECK ([Intentos] >= 0),
    CONSTRAINT [FK_EnviosCorreo_Facturas_FacturaId] FOREIGN KEY ([FacturaId]) REFERENCES [Facturas] ([Id]) ON DELETE NO ACTION
);

CREATE TABLE [FacturasDetalle] (
    [Id] int NOT NULL IDENTITY,
    [FacturaId] int NOT NULL,
    [Descripcion] varchar(max) NOT NULL,
    [Cantidad] decimal(12,2) NOT NULL,
    [PrecioUnitario] decimal(12,2) NOT NULL,
    [TotalLinea] decimal(12,2) NOT NULL,
    CONSTRAINT [PK_FacturasDetalle] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_FacturasDetalle_Facturas_FacturaId] FOREIGN KEY ([FacturaId]) REFERENCES [Facturas] ([Id]) ON DELETE NO ACTION
);

CREATE TABLE [Pagos] (
    [Id] int NOT NULL IDENTITY,
    [FacturaId] int NOT NULL,
    [Metodo] varchar(20) NOT NULL,
    [Monto] decimal(12,2) NOT NULL,
    [Referencia] varchar(max) NULL,
    [FechaPago] datetime2 NOT NULL,
    [RegistradoPorId] int NOT NULL,
    CONSTRAINT [PK_Pagos] PRIMARY KEY ([Id]),
    CONSTRAINT [CK_Pagos_Metodo] CHECK ([Metodo] IN (N'Efectivo', N'Tarjeta', N'Transferencia')),
    CONSTRAINT [CK_Pagos_Referencia] CHECK ([Metodo] = N'Efectivo' OR ([Referencia] IS NOT NULL AND LEN(LTRIM(RTRIM([Referencia]))) > 0)),
    CONSTRAINT [FK_Pagos_AspNetUsers_RegistradoPorId] FOREIGN KEY ([RegistradoPorId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE NO ACTION,
    CONSTRAINT [FK_Pagos_Facturas_FacturaId] FOREIGN KEY ([FacturaId]) REFERENCES [Facturas] ([Id]) ON DELETE NO ACTION
);

CREATE TABLE [IntentosEnvioCorreo] (
    [Id] int NOT NULL IDENTITY,
    [EnvioCorreoId] int NOT NULL,
    [Destino] varchar(max) NOT NULL,
    [FechaIntento] datetime2 NOT NULL,
    [Exitoso] bit NOT NULL,
    [DetalleError] varchar(max) NULL,
    CONSTRAINT [PK_IntentosEnvioCorreo] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_IntentosEnvioCorreo_EnviosCorreo_EnvioCorreoId] FOREIGN KEY ([EnvioCorreoId]) REFERENCES [EnviosCorreo] ([Id]) ON DELETE NO ACTION
);

CREATE INDEX [IX_AlertasMantenimiento_TipoServicioId] ON [AlertasMantenimiento] ([TipoServicioId]);

CREATE INDEX [IX_AlertasMantenimiento_VehiculoId] ON [AlertasMantenimiento] ([VehiculoId]);

CREATE INDEX [IX_AspNetRoleClaims_RoleId] ON [AspNetRoleClaims] ([RoleId]);

CREATE UNIQUE INDEX [RoleNameIndex] ON [AspNetRoles] ([NormalizedName]) WHERE [NormalizedName] IS NOT NULL;

CREATE INDEX [IX_AspNetUserClaims_UserId] ON [AspNetUserClaims] ([UserId]);

CREATE INDEX [IX_AspNetUserLogins_UserId] ON [AspNetUserLogins] ([UserId]);

CREATE INDEX [IX_AspNetUserRoles_RoleId] ON [AspNetUserRoles] ([RoleId]);

CREATE UNIQUE INDEX [EmailIndex] ON [AspNetUsers] ([NormalizedEmail]);

CREATE UNIQUE INDEX [UserNameIndex] ON [AspNetUsers] ([NormalizedUserName]) WHERE [NormalizedUserName] IS NOT NULL;

CREATE INDEX [IX_Bitacoras_UsuarioId] ON [Bitacoras] ([UsuarioId]);

CREATE UNIQUE INDEX [IX_Clientes_Identificacion] ON [Clientes] ([Identificacion]);

CREATE UNIQUE INDEX [IX_Clientes_UsuarioId] ON [Clientes] ([UsuarioId]) WHERE [UsuarioId] IS NOT NULL;

CREATE UNIQUE INDEX [IX_CodigosOBD_Codigo] ON [CodigosOBD] ([Codigo]);

CREATE INDEX [IX_EnviosCorreo_FacturaId] ON [EnviosCorreo] ([FacturaId]);

CREATE INDEX [IX_Facturas_ClienteId] ON [Facturas] ([ClienteId]);

CREATE INDEX [IX_Facturas_EmitidaPorId] ON [Facturas] ([EmitidaPorId]);

CREATE UNIQUE INDEX [IX_Facturas_Numero] ON [Facturas] ([Numero]);

CREATE UNIQUE INDEX [IX_Facturas_OrdenId] ON [Facturas] ([OrdenId]) WHERE [Estado] <> 'Anulada';

CREATE INDEX [IX_FacturasDetalle_FacturaId] ON [FacturasDetalle] ([FacturaId]);

CREATE INDEX [IX_IntentosEnvioCorreo_EnvioCorreoId] ON [IntentosEnvioCorreo] ([EnvioCorreoId]);

CREATE INDEX [IX_OrdenesCodigosOBD_CodigoObdId] ON [OrdenesCodigosOBD] ([CodigoObdId]);

CREATE INDEX [IX_OrdenesDetalle_OrdenId] ON [OrdenesDetalle] ([OrdenId]);

CREATE INDEX [IX_OrdenesDetalle_TipoServicioId] ON [OrdenesDetalle] ([TipoServicioId]);

CREATE INDEX [IX_OrdenesTrabajo_ClienteId] ON [OrdenesTrabajo] ([ClienteId]);

CREATE INDEX [IX_OrdenesTrabajo_CreadaPorId] ON [OrdenesTrabajo] ([CreadaPorId]);

CREATE INDEX [IX_OrdenesTrabajo_MecanicoId] ON [OrdenesTrabajo] ([MecanicoId]);

CREATE UNIQUE INDEX [IX_OrdenesTrabajo_Numero] ON [OrdenesTrabajo] ([Numero]);

CREATE UNIQUE INDEX [IX_OrdenesTrabajo_VehiculoId] ON [OrdenesTrabajo] ([VehiculoId]) WHERE [Estado] <> 'Entregada' AND [Estado] <> 'Cancelada';

CREATE UNIQUE INDEX [IX_Pagos_FacturaId] ON [Pagos] ([FacturaId]);

CREATE INDEX [IX_Pagos_RegistradoPorId] ON [Pagos] ([RegistradoPorId]);

CREATE UNIQUE INDEX [IX_TiposServicio_Nombre] ON [TiposServicio] ([Nombre]);

CREATE INDEX [IX_Vehiculos_ClienteId] ON [Vehiculos] ([ClienteId]);

CREATE UNIQUE INDEX [IX_Vehiculos_Placa] ON [Vehiculos] ([Placa]);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261107222909_InicialPitStop', N'10.0.14');

COMMIT;
GO

