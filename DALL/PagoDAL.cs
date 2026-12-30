using System;
using System.Data;
using Microsoft.Data.SqlClient;

namespace DL
{
    public class PagoDAL
    {
        private readonly DBHelper db = new DBHelper();

        public DataTable ObtenerPagos()
        {
            string query = @"
SELECT
    p.Id,
    c.Nombre AS Cliente,
    p.FechaPago,
    p.FechaVencimiento,
    p.Monto,
    p.MetodoPago,
    p.Concepto,
    p.Usuario
FROM dbo.Pagos p WITH (NOLOCK)
INNER JOIN dbo.Clientes c WITH (NOLOCK) ON c.Id = p.ClienteId
ORDER BY p.FechaPago DESC, p.Id DESC;";

            return db.ExecuteQuery(query, null, 45);
        }

        public int RegistrarPagoConId(
            int clienteId,
            DateTime fechaPago,
            DateTime fechaVencimiento,
            decimal monto,
            string metodoPago,
            string concepto,
            string usuario)
        {
            string query = @"INSERT INTO Pagos
                     (ClienteId, FechaPago, FechaVencimiento, Monto, MetodoPago, Concepto, Usuario)
                     OUTPUT INSERTED.Id
                     VALUES
                     (@ClienteId, @FechaPago, @FechaVencimiento, @Monto, @MetodoPago, @Concepto, @Usuario)";

            SqlParameter[] parametros =
            {
                new SqlParameter("@ClienteId", clienteId),
                new SqlParameter("@FechaPago", fechaPago),
                new SqlParameter("@FechaVencimiento", fechaVencimiento),
                new SqlParameter("@Monto", monto),
                new SqlParameter("@MetodoPago", metodoPago),
                new SqlParameter("@Concepto", concepto),
                new SqlParameter("@Usuario", usuario)
            };

            return Convert.ToInt32(db.ExecuteScalar(query, parametros));
        }

        public int RegistrarPagoConId(SqlConnection conn, SqlTransaction tx,
             int clienteId, DateTime fechaPago, DateTime fechaVencimiento,
             decimal monto, string metodoPago, string concepto, string usuario)
        {
            string query = @"INSERT INTO Pagos
                     (ClienteId, FechaPago, FechaVencimiento, Monto, MetodoPago, Concepto, Usuario)
                     OUTPUT INSERTED.Id
                     VALUES
                     (@ClienteId, @FechaPago, @FechaVencimiento, @Monto, @MetodoPago, @Concepto, @Usuario)";

            using (SqlCommand cmd = new SqlCommand(query, conn, tx))
            {
                cmd.Parameters.AddWithValue("@ClienteId", clienteId);
                cmd.Parameters.AddWithValue("@FechaPago", fechaPago);
                cmd.Parameters.AddWithValue("@FechaVencimiento", fechaVencimiento);
                cmd.Parameters.AddWithValue("@Monto", monto);
                cmd.Parameters.AddWithValue("@MetodoPago", metodoPago);
                cmd.Parameters.AddWithValue("@Concepto", concepto);
                cmd.Parameters.AddWithValue("@Usuario", usuario);

                return Convert.ToInt32(cmd.ExecuteScalar());
            }
        }

        /// <summary>Pago ya registrado, para emitir la factura sin volver a cobrar.</summary>
        public DataRow? ObtenerPagoPorId(int pagoId)
        {
            if (pagoId <= 0)
                return null;

            string query = @"
SELECT TOP 1
    Id,
    ClienteId,
    FechaPago,
    FechaVencimiento,
    Monto,
    MetodoPago,
    Concepto,
    Usuario
FROM dbo.Pagos
WHERE Id = @PagoId;";

            SqlParameter[] parametros = { new SqlParameter("@PagoId", pagoId) };
            DataTable dt = db.ExecuteQuery(query, parametros);
            return dt.Rows.Count > 0 ? dt.Rows[0] : null;
        }

        /// <summary>Cobro web reciente de este miembro, para no volver a cobrar si el registro quedó en otra base.</summary>
        public DataRow? ObtenerPagoWebReciente(int clienteId, decimal monto)
        {
            if (clienteId <= 0 || monto <= 0)
                return null;

            string query = @"
SELECT TOP 1
    Id,
    ClienteId,
    FechaPago,
    Monto,
    Concepto
FROM dbo.Pagos
WHERE ClienteId = @ClienteId
  AND Monto = @Monto
  AND Concepto LIKE N'Pago web%'
  AND CAST(FechaPago AS date) >= CAST(DATEADD(day, -2, GETDATE()) AS date)
ORDER BY Id DESC;";

            SqlParameter[] parametros =
            {
                new SqlParameter("@ClienteId", clienteId),
                new SqlParameter("@Monto", monto),
            };
            DataTable dt = db.ExecuteQuery(query, parametros);
            return dt.Rows.Count > 0 ? dt.Rows[0] : null;
        }

        /// <summary>Último pago del miembro, por fecha e Id.</summary>
        public DataRow? ObtenerUltimoPagoPorCliente(int clienteId)
        {
            if (clienteId <= 0)
                return null;

            string query = @"
SELECT TOP 1
    Id,
    ClienteId,
    FechaPago,
    FechaVencimiento,
    Monto,
    MetodoPago,
    Concepto,
    Usuario
FROM dbo.Pagos
WHERE ClienteId = @ClienteId
ORDER BY FechaPago DESC, Id DESC;";

            SqlParameter[] parametros = { new SqlParameter("@ClienteId", clienteId) };
            DataTable dt = db.ExecuteQuery(query, parametros);
            return dt.Rows.Count > 0 ? dt.Rows[0] : null;
        }

        public void RevertirPagoMembresia(int pagoId, int cajaMovimientoId, string usuario)
        {
            using SqlConnection conn = new SqlConnection(db.ConnectionString);
            conn.Open();
            using SqlTransaction tx = conn.BeginTransaction();

            try
            {
                SqlCommand cmdGet = new SqlCommand(@"
                    SELECT ClienteId, Monto, Concepto
                    FROM Pagos
                    WHERE Id = @PagoId", conn, tx);

                cmdGet.Parameters.AddWithValue("@PagoId", pagoId);

                using (var reader = cmdGet.ExecuteReader())
                {
                    if (!reader.Read())
                        throw new Exception("Pago de membresía no encontrado.");
                }

                SqlCommand cmdDelete = new SqlCommand("DELETE FROM Pagos WHERE Id = @PagoId", conn, tx);
                cmdDelete.Parameters.AddWithValue("@PagoId", pagoId);
                cmdDelete.ExecuteNonQuery();

                if (cajaMovimientoId > 0)
                {
                    CajaDAL cajaDAL = new CajaDAL();
                    cajaDAL.RevertirMovimientoEnTransaccion(conn, tx, cajaMovimientoId, usuario);
                }

                tx.Commit();
            }
            catch
            {
                tx.Rollback();
                throw;
            }
        }
    }
}
