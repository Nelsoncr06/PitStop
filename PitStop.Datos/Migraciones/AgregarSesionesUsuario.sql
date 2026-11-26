BEGIN TRANSACTION;
CREATE TABLE [SesionesUsuario] (
    [Id] uniqueidentifier NOT NULL,
    [UsuarioId] int NOT NULL,
    [FechaCreacionUtc] datetime2 NOT NULL,
    [UltimaActividadUtc] datetime2 NOT NULL,
    [FechaRevocacionUtc] datetime2 NULL,
    CONSTRAINT [PK_SesionesUsuario] PRIMARY KEY ([Id]),
    CONSTRAINT [FK_SesionesUsuario_AspNetUsers_UsuarioId] FOREIGN KEY ([UsuarioId]) REFERENCES [AspNetUsers] ([Id]) ON DELETE NO ACTION
);

CREATE INDEX [IX_SesionesUsuario_UsuarioId] ON [SesionesUsuario] ([UsuarioId]);

INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
VALUES (N'20261109021838_AgregarSesionesUsuario', N'10.0.14');

COMMIT;
GO

