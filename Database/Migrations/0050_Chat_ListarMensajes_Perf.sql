-- Chat WhatsApp: índice para ListarMensajes / lista de conversaciones.
-- Destino: SchemaVersion 50. Idempotente.
-- Evita escanear todo RegistroMensajes al abrir un hilo (timeout 30s).
-- SchemaVersion lo registra el MigrationRunner (no insertar aquí).

IF OBJECT_ID(N'dbo.RegistroMensajes', N'U') IS NOT NULL
   AND NOT EXISTS (
        SELECT 1 FROM sys.indexes
        WHERE name = N'IX_RegistroMensajes_Cliente_Estado_Id'
          AND object_id = OBJECT_ID(N'dbo.RegistroMensajes'))
BEGIN
    CREATE INDEX IX_RegistroMensajes_Cliente_Estado_Id
        ON dbo.RegistroMensajes (ClienteId, Estado, Id DESC)
        INCLUDE (FechaEnvio, FechaCreacion, Tipo);
END
GO
