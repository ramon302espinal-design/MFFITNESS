-- Ficha de salud: casilla Ninguno en lesiones.
-- Destino: SchemaVersion 53.
-- Idempotente. Las fichas sin lesión marcada quedan como Ninguno.

IF COL_LENGTH('dbo.ClienteFichaSalud', 'NingunaLesion') IS NULL
    ALTER TABLE dbo.ClienteFichaSalud ADD NingunaLesion BIT NOT NULL CONSTRAINT DF_CFS_NingunaLesion DEFAULT(0);
GO

UPDATE dbo.ClienteFichaSalud
SET NingunaLesion = 1
WHERE NingunaLesion = 0
  AND LesionHombro = 0
  AND LesionRodilla = 0
  AND LesionEspalda = 0
  AND LesionCuello = 0
  AND LesionTobillo = 0
  AND LesionCadera = 0
  AND LesionOtro = 0;
GO
