-- Mora diaria editable por préstamo (RD$/día). Default 50 (regla histórica).
-- Destino: SchemaVersion 49. Idempotente PROD (MF CYBER DB) y DEV.
-- Reglas de aplicación sin cambio: gracia 3 días; desde día 3 → N × MoraDiaria.
-- SchemaVersion lo registra el MigrationRunner (no insertar aquí).

IF COL_LENGTH(N'dbo.PrestamosCuotas', N'MoraDiaria') IS NULL
BEGIN
    ALTER TABLE dbo.PrestamosCuotas
    ADD MoraDiaria DECIMAL(18,2) NOT NULL
        CONSTRAINT DF_PrestamosCuotas_MoraDiaria DEFAULT (50);
END
GO

IF OBJECT_ID(N'dbo.PrestamosCuotas', N'U') IS NOT NULL
   AND COL_LENGTH(N'dbo.PrestamosCuotas', N'MoraDiaria') IS NOT NULL
   AND NOT EXISTS (
        SELECT 1
        FROM sys.check_constraints
        WHERE name = N'CK_PrestamosCuotas_MoraDiaria'
          AND parent_object_id = OBJECT_ID(N'dbo.PrestamosCuotas'))
BEGIN
    ALTER TABLE dbo.PrestamosCuotas
    ADD CONSTRAINT CK_PrestamosCuotas_MoraDiaria
        CHECK (MoraDiaria >= 0);
END
GO

-- Préstamos previos con mora activa: aseguran el default histórico.
IF OBJECT_ID(N'dbo.PrestamosCuotas', N'U') IS NOT NULL
   AND COL_LENGTH(N'dbo.PrestamosCuotas', N'MoraDiaria') IS NOT NULL
BEGIN
    UPDATE dbo.PrestamosCuotas
    SET MoraDiaria = 50
    WHERE ActivarMora = 1
      AND MoraDiaria <= 0;
END
GO
