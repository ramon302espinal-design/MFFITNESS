-- Congelación: quita el aviso de reactivar "desde el día ancla".
-- Congelar / descongelar queda libre; el registro (CongelacionesMembresia + historial) no cambia.
-- Destino: SchemaVersion 54. Idempotente. SchemaVersion lo registra el MigrationRunner.

IF EXISTS (SELECT 1 FROM dbo.MensajesAutomaticos WHERE Tipo = N'CONGELACION_MEMBRESIA')
BEGIN
    UPDATE dbo.MensajesAutomaticos
    SET Plantilla =
        N'Hola {CLIENTE}.' + CHAR(13) + CHAR(10) + CHAR(13) + CHAR(10) +
        N'Tu membresia ha sido congelada.' + CHAR(13) + CHAR(10) + CHAR(13) + CHAR(10) +
        N'Motivo:' + CHAR(13) + CHAR(10) + N'{MOTIVO}' + CHAR(13) + CHAR(10) + CHAR(13) + CHAR(10) +
        N'Fecha de congelacion:' + CHAR(13) + CHAR(10) + N'{FECHA_CONGELACION}' + CHAR(13) + CHAR(10) + CHAR(13) + CHAR(10) +
        N'Dias de membresia restantes al congelar:' + CHAR(13) + CHAR(10) + N'{DIAS_RESTANTES}' + CHAR(13) + CHAR(10) + CHAR(13) + CHAR(10) +
        N'Vencimiento original del plan:' + CHAR(13) + CHAR(10) + N'{FECHA_FIN_ORIGINAL}' + CHAR(13) + CHAR(10) + CHAR(13) + CHAR(10) +
        N'Pasa por recepcion para reactivar tu acceso cuando corresponda.',
        FechaModificacion = GETDATE()
    WHERE Tipo = N'CONGELACION_MEMBRESIA';
END
GO
