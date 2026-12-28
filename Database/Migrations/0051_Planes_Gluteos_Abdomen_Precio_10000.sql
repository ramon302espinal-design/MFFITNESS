-- Precio GLUTEOS GRANDE / ABDOMEN PLANO = 10000.00 mensual.
-- Destino: SchemaVersion 51.
-- Idempotente. Solo actualiza el catálogo dbo.Planes.
-- No toca caja, pagos, historial, membresías ni deudas ya registradas:
-- cobro POS, renovación, financiamiento, Estado (KPI), reportes y puente web
-- leen Precio del catálogo Activo=1.

UPDATE dbo.Planes
SET Precio = 10000.00,
    DuracionDias = ISNULL(NULLIF(DuracionDias, 0), 30),
    Activo = 1
WHERE Nombre IN (N'GLUTEOS GRANDE', N'ABDOMEN PLANO');
GO
