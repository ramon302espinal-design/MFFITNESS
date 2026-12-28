-- Ficha de salud: experiencia "Otra" + detalle libre.
-- Destino: SchemaVersion 52.
-- Idempotente. No altera fichas existentes.

IF COL_LENGTH('dbo.ClienteFichaSalud', 'ExperienciaOtraDetalle') IS NULL
    ALTER TABLE dbo.ClienteFichaSalud ADD ExperienciaOtraDetalle NVARCHAR(200) NULL;
GO
