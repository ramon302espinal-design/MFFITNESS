using Microsoft.Data.SqlClient;
using System;
using System.Data;

namespace DL
{
    /// <summary>Consultas de solo lectura para el puente entre la web y el POS.</summary>
    public class WebBridgeDAL
    {
        private readonly DBHelper db = new DBHelper();

        public DataTable Salud()
        {
            const string query = @"
SELECT DB_NAME() AS base,
       (SELECT MAX(Version) FROM SchemaVersion WHERE EsActual = 1) AS esquema,
       (SELECT COUNT(*) FROM Clientes WHERE Activo = 1 AND Nombre <> N'VISITANTE (SISTEMA)') AS clientes,
       (SELECT COUNT(*) FROM Membresias WHERE Activa = 1 AND FechaFin >= CAST(GETDATE() AS date)) AS membresiasActivas,
       (SELECT COUNT(*) FROM Deudas WHERE Estado = 'ACTIVA' AND Saldo > 0) AS deudasActivas,
       (SELECT ISNULL(SUM(Saldo), 0) FROM Deudas WHERE Estado = 'ACTIVA') AS saldoDeudas,
       (SELECT COUNT(*) FROM Pagos) AS pagos,
       (SELECT COUNT(*) FROM Productos WHERE Activo = 1) AS productos,
       (SELECT TOP 1 Estado FROM Caja ORDER BY Id DESC) AS caja;";
            return db.ExecuteQuery(query);
        }

        public DataTable Planes()
        {
            const string query = @"
SELECT Id AS id, Nombre AS nombre, Precio AS precio, DuracionDias AS duracionDias, Activo AS activo
FROM Planes
ORDER BY Nombre;";
            return db.ExecuteQuery(query);
        }

        public bool ClienteRegistrado(string telefono)
        {
            string digitos = "";
            foreach (char ch in telefono ?? "")
            {
                if (char.IsDigit(ch)) digitos += ch;
            }
            if (digitos.Length < 10) return false;
            string ultimos10 = digitos.Length > 10 ? digitos[^10..] : digitos;

            const string query = @"
SELECT CASE WHEN EXISTS (
  SELECT 1
  FROM Clientes
  WHERE Activo = 1
    AND Nombre <> N'VISITANTE (SISTEMA)'
    AND Telefono IS NOT NULL
    AND RIGHT(
          REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(
            ISNULL(Telefono, ''), N'whatsapp:', N''), N'+', N''), N'-', N''), N' ', N''), N'(', N''), N')', N''),
          10) = @Ultimos10
) THEN 1 ELSE 0 END;";
            DataTable dt = db.ExecuteQuery(query, new[] { new SqlParameter("@Ultimos10", ultimos10) });
            return dt.Rows.Count > 0 && Convert.ToInt32(dt.Rows[0][0]) == 1;
        }

        public DataRow? PlanPorNombre(string nombre)
        {
            const string query = @"
SELECT TOP 1 Id, Nombre, Precio, DuracionDias, Activo
FROM Planes
WHERE UPPER(LTRIM(RTRIM(Nombre))) = UPPER(LTRIM(RTRIM(@Nombre)))
ORDER BY Activo DESC, Id;";
            DataTable dt = db.ExecuteQuery(query, new[] { new SqlParameter("@Nombre", nombre) });
            return dt.Rows.Count > 0 ? dt.Rows[0] : null;
        }

        public DataTable Miembros(string? busqueda)
        {
            string filtro = string.IsNullOrWhiteSpace(busqueda)
                ? ""
                : @" AND (
                        c.Nombre LIKE @Like
                        OR c.Telefono LIKE @Like
                        OR REPLACE(REPLACE(REPLACE(ISNULL(c.Telefono, ''), '-', ''), ' ', ''), '+', '') LIKE @Digitos
                   )";

            string query = $@"
SELECT TOP 300
  c.ID AS id,
  c.Nombre AS nombre,
  c.Telefono AS telefono,
  c.Email AS email,
  c.Activo AS activo,
  m.Id AS membresiaId,
  p.Nombre AS planNombre,
  CONVERT(varchar(10), m.FechaInicio, 23) AS inicio,
  CONVERT(varchar(10), m.FechaFin, 23) AS fin,
  CAST(CASE WHEN m.Activa = 1 AND m.FechaFin >= CAST(GETDATE() AS date) THEN 1 ELSE 0 END AS bit) AS vigente
FROM Clientes c
OUTER APPLY (
  SELECT TOP 1 Id, PlanId, FechaInicio, FechaFin, Activa
  FROM Membresias
  WHERE ClienteId = c.ID
  ORDER BY Activa DESC, FechaFin DESC, Id DESC
) m
LEFT JOIN Planes p ON p.Id = m.PlanId
WHERE c.Nombre <> N'VISITANTE (SISTEMA)'
{filtro}
ORDER BY c.Nombre;";

            if (string.IsNullOrWhiteSpace(busqueda))
                return db.ExecuteQuery(query);

            string limpio = busqueda.Trim();
            string digitos = "";
            foreach (char ch in limpio)
            {
                if (char.IsDigit(ch)) digitos += ch;
            }

            return db.ExecuteQuery(query, new[]
            {
                new SqlParameter("@Like", "%" + limpio + "%"),
                new SqlParameter("@Digitos", "%" + (digitos.Length > 0 ? digitos : limpio) + "%"),
            });
        }

        public DataTable DeudasActivas()
        {
            const string query = @"
SELECT TOP 80
  d.Id AS id,
  d.ClienteId AS clienteId,
  c.Nombre AS nombre,
  c.Telefono AS telefono,
  d.Concepto AS concepto,
  d.Saldo AS saldo,
  d.Estado AS estado,
  CONVERT(varchar(10), d.FechaVencimiento, 23) AS vence
FROM Deudas d
INNER JOIN Clientes c ON c.ID = d.ClienteId
WHERE d.Estado = 'ACTIVA' AND d.Saldo > 0
ORDER BY d.FechaVencimiento, d.Id;";
            return db.ExecuteQuery(query);
        }

        public DataTable PagosRecientes()
        {
            const string query = @"
SELECT TOP 40
  p.Id AS id,
  p.ClienteId AS clienteId,
  c.Nombre AS nombre,
  p.Monto AS monto,
  p.MetodoPago AS metodo,
  p.Concepto AS concepto,
  CONVERT(varchar(19), p.FechaPago, 120) AS fecha
FROM Pagos p
LEFT JOIN Clientes c ON c.ID = p.ClienteId
ORDER BY p.FechaPago DESC, p.Id DESC;";
            return db.ExecuteQuery(query);
        }
    }
}
