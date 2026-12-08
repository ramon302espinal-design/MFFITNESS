using Microsoft.Data.SqlClient;
using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;

namespace DL
{
    public class ChatDAL
    {
        private readonly DBHelper db = new DBHelper();
        private static bool _schemaReady;
        private static bool _chatIndexesReady;
        private static bool _chatIndexAttempted;
        private static readonly object SchemaLock = new();
        private const int ChatReadTimeoutSeconds = 15;
        private const int MaxVentanaMensajes = 500;

        public void EnsureSchema()
        {
            if (_schemaReady)
            {
                TryEnsureChatIndexes();
                return;
            }

            lock (SchemaLock)
            {
                if (_schemaReady)
                {
                    TryEnsureChatIndexes();
                    return;
                }

                db.ExecuteNonQuery(@"
IF NOT EXISTS (SELECT 1 FROM sys.tables WHERE name = N'ChatMensajes')
BEGIN
    CREATE TABLE dbo.ChatMensajes
    (
        Id INT IDENTITY(1,1) NOT NULL PRIMARY KEY,
        ClienteId INT NOT NULL
            CONSTRAINT FK_ChatMensajes_Clientes REFERENCES dbo.Clientes(ID),
        Direccion NVARCHAR(10) NOT NULL,
        Cuerpo NVARCHAR(MAX) NOT NULL,
        Estado NVARCHAR(20) NOT NULL
            CONSTRAINT DF_ChatMensajes_Estado DEFAULT (N'ENVIADO'),
        TwilioMessageSid NVARCHAR(64) NULL,
        Usuario NVARCHAR(100) NULL,
        Fecha DATETIME2 NOT NULL
            CONSTRAINT DF_ChatMensajes_Fecha DEFAULT (SYSDATETIME()),
        Leido BIT NOT NULL
            CONSTRAINT DF_ChatMensajes_Leido DEFAULT (0),
        DetalleError NVARCHAR(500) NULL
    );

    CREATE INDEX IX_ChatMensajes_Cliente_Fecha
        ON dbo.ChatMensajes (ClienteId, Fecha DESC);

    CREATE INDEX IX_ChatMensajes_Entrada_NoLeido
        ON dbo.ChatMensajes (ClienteId, Leido)
        WHERE Direccion = N'ENTRADA';
END

IF NOT EXISTS (
    SELECT 1 FROM sys.indexes
    WHERE name = N'UX_ChatMensajes_TwilioSid'
      AND object_id = OBJECT_ID(N'dbo.ChatMensajes'))
BEGIN
    CREATE UNIQUE INDEX UX_ChatMensajes_TwilioSid
        ON dbo.ChatMensajes (TwilioMessageSid)
        WHERE TwilioMessageSid IS NOT NULL;
END

IF COL_LENGTH(N'dbo.ChatMensajes', N'Origen') IS NULL
    ALTER TABLE dbo.ChatMensajes ADD Origen NVARCHAR(20) NULL;

IF COL_LENGTH(N'dbo.ChatMensajes', N'ContentSid') IS NULL
    ALTER TABLE dbo.ChatMensajes ADD ContentSid NVARCHAR(64) NULL;");

                _schemaReady = true;
            }

            TryEnsureChatIndexes();
        }

        /// <summary>
        /// Índices de lectura del chat. Una sola tentativa; no retiene SchemaLock durante el DDL.
        /// </summary>
        private void TryEnsureChatIndexes()
        {
            if (_chatIndexesReady || _chatIndexAttempted)
                return;

            lock (SchemaLock)
            {
                if (_chatIndexesReady || _chatIndexAttempted)
                    return;
                _chatIndexAttempted = true;
            }

            try
            {
                db.ExecuteNonQuery(@"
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

IF OBJECT_ID(N'dbo.ChatMensajes', N'U') IS NOT NULL
   AND NOT EXISTS (
        SELECT 1 FROM sys.indexes
        WHERE name = N'IX_ChatMensajes_Cliente_Fecha'
          AND object_id = OBJECT_ID(N'dbo.ChatMensajes'))
BEGIN
    CREATE INDEX IX_ChatMensajes_Cliente_Fecha
        ON dbo.ChatMensajes (ClienteId, Fecha DESC);
END", null, 90);
                _chatIndexesReady = true;
            }
            catch
            {
                // Queries acotadas siguen; la migración 0050 puede crear el índice aparte.
            }
        }

        public DataTable ListarConversaciones(string? filtroNombre)
        {
            EnsureSchema();

            string filtro = string.IsNullOrWhiteSpace(filtroNombre)
                ? string.Empty
                : @" AND (
                        c.Nombre LIKE @Filtro
                        OR ISNULL(c.Telefono, N'') LIKE @Filtro
                        OR (
                            @Digitos <> N''
                            AND REPLACE(REPLACE(REPLACE(REPLACE(REPLACE(ISNULL(c.Telefono, N''), N' ', N''), N'-', N''), N'+', N''), N'(', N''), N')', N'') LIKE @Digitos
                        )
                    ) ";

            // Sin filtro: solo hilos con actividad (como WhatsApp).
            // Con filtro: también miembros que coinciden (para iniciar chat nuevo).
            bool hayFiltro = !string.IsNullOrWhiteSpace(filtroNombre);
            string fromClientes = hayFiltro
                ? "FROM dbo.Clientes c WITH (NOLOCK)"
                : @"FROM (
    SELECT ClienteId FROM dbo.ChatMensajes WITH (NOLOCK) GROUP BY ClienteId
    UNION
    SELECT ClienteId
    FROM dbo.RegistroMensajes WITH (NOLOCK)
    WHERE Estado IN (N'ENVIADO', N'ERROR', N'PENDIENTE')
    GROUP BY ClienteId
) act
INNER JOIN dbo.Clientes c WITH (NOLOCK) ON c.ID = act.ClienteId";

            string query = $@"
SELECT
    c.ID AS ClienteId,
    c.Nombre,
    ISNULL(c.Telefono, N'') AS Telefono,
    CASE
        WHEN chat.Fecha IS NULL THEN auto.Cuerpo
        WHEN auto.Fecha IS NULL THEN chat.Cuerpo
        WHEN auto.Fecha >= chat.Fecha THEN auto.Cuerpo
        ELSE chat.Cuerpo
    END AS UltimoMensaje,
    CASE
        WHEN chat.Fecha IS NULL THEN auto.Fecha
        WHEN auto.Fecha IS NULL THEN chat.Fecha
        WHEN auto.Fecha >= chat.Fecha THEN auto.Fecha
        ELSE chat.Fecha
    END AS UltimaFecha,
    ISNULL(nl.Cantidad, 0) AS NoLeidos
{fromClientes}
OUTER APPLY (
    SELECT TOP (1) cm.Cuerpo, cm.Fecha
    FROM dbo.ChatMensajes cm WITH (NOLOCK)
    WHERE cm.ClienteId = c.ID
    ORDER BY cm.Fecha DESC, cm.Id DESC
) chat
OUTER APPLY (
    SELECT TOP (1)
        rm.Mensaje AS Cuerpo,
        COALESCE(rm.FechaEnvio, rm.FechaCreacion) AS Fecha
    FROM dbo.RegistroMensajes rm WITH (NOLOCK)
    WHERE rm.ClienteId = c.ID
      AND rm.Estado IN (N'ENVIADO', N'ERROR', N'PENDIENTE')
    ORDER BY rm.Id DESC
) auto
LEFT JOIN (
    SELECT ClienteId, COUNT(*) AS Cantidad
    FROM dbo.ChatMensajes WITH (NOLOCK)
    WHERE Direccion = N'ENTRADA' AND Leido = 0
    GROUP BY ClienteId
) nl ON nl.ClienteId = c.ID
WHERE c.Telefono IS NOT NULL
  AND LTRIM(RTRIM(c.Telefono)) <> N''
  {filtro}
ORDER BY
    CASE WHEN chat.Fecha IS NULL AND auto.Fecha IS NULL THEN 1 ELSE 0 END,
    CASE
        WHEN chat.Fecha IS NULL THEN auto.Fecha
        WHEN auto.Fecha IS NULL THEN chat.Fecha
        WHEN auto.Fecha >= chat.Fecha THEN auto.Fecha
        ELSE chat.Fecha
    END DESC,
    c.Nombre ASC;";

            if (!hayFiltro)
                return db.ExecuteQuery(query, null, ChatReadTimeoutSeconds);

            string textoFiltro = filtroNombre!.Trim();
            string digitos = new string(textoFiltro.Where(char.IsDigit).ToArray());
            SqlParameter[] parametros =
            {
                new SqlParameter("@Filtro", "%" + textoFiltro + "%"),
                new SqlParameter("@Digitos", string.IsNullOrEmpty(digitos) ? string.Empty : "%" + digitos + "%")
            };
            return db.ExecuteQuery(query, parametros, ChatReadTimeoutSeconds);
        }

        public DataTable ListarMensajes(int clienteId) =>
            ListarMensajes(clienteId, takeUltimos: null);

        /// <summary>
        /// Historial del hilo. Si <paramref name="takeUltimos"/> tiene valor, solo trae los N más recientes
        /// (cronológico ASC) para no congelar la UI con historiales enormes.
        /// Dos lecturas simples + merge en memoria: evita planes UNION lentos / timeouts.
        /// </summary>
        public DataTable ListarMensajes(int clienteId, int? takeUltimos)
        {
            EnsureSchema();

            int take = takeUltimos is int t && t > 0
                ? Math.Clamp(t, 1, MaxVentanaMensajes)
                : MaxVentanaMensajes;

            // TOP literal (no @Take): plan estable con seek por ClienteId.
            string queryChat = $@"
SELECT TOP ({take})
    CAST(Id AS BIGINT) AS Id,
    ClienteId,
    Direccion,
    Cuerpo,
    Estado,
    Usuario,
    Fecha,
    CAST(0 AS BIT) AS EsAutomatico,
    CAST(NULL AS NVARCHAR(50)) AS TipoAutomatico,
    ISNULL(Origen, N'MANUAL') AS Origen,
    DetalleError
FROM dbo.ChatMensajes WITH (NOLOCK)
WHERE ClienteId = @ClienteId
ORDER BY Fecha DESC, Id DESC;";

            // Sin Respuesta NVARCHAR(MAX): evita leer LOBs en el hot path del hilo.
            string queryAuto = $@"
SELECT TOP ({take})
    CAST(1000000000 AS BIGINT) + CAST(Id AS BIGINT) AS Id,
    ClienteId,
    N'SALIDA' AS Direccion,
    Mensaje AS Cuerpo,
    Estado,
    CAST(NULL AS NVARCHAR(100)) AS Usuario,
    COALESCE(FechaEnvio, FechaCreacion) AS Fecha,
    CAST(1 AS BIT) AS EsAutomatico,
    Tipo AS TipoAutomatico,
    N'AUTO' AS Origen,
    CAST(NULL AS NVARCHAR(500)) AS DetalleError
FROM dbo.RegistroMensajes WITH (NOLOCK)
WHERE ClienteId = @ClienteId
  AND Estado IN (N'ENVIADO', N'ERROR', N'PENDIENTE')
ORDER BY Id DESC;";

            DataTable chat;
            DataTable auto;
            try
            {
                chat = db.ExecuteQuery(
                    queryChat,
                    new[] { new SqlParameter("@ClienteId", clienteId) },
                    ChatReadTimeoutSeconds);
            }
            catch
            {
                chat = CrearTablaMensajesVacia();
            }

            try
            {
                auto = db.ExecuteQuery(
                    queryAuto,
                    new[] { new SqlParameter("@ClienteId", clienteId) },
                    ChatReadTimeoutSeconds);
            }
            catch
            {
                // Si fallan los automáticos, igual mostramos el chat manual (como WhatsApp).
                auto = CrearTablaMensajesVacia();
            }

            return FusionarVentanaMensajes(chat, auto, take);
        }

        private static DataTable CrearTablaMensajesVacia()
        {
            var dt = new DataTable();
            dt.Columns.Add("Id", typeof(long));
            dt.Columns.Add("ClienteId", typeof(int));
            dt.Columns.Add("Direccion", typeof(string));
            dt.Columns.Add("Cuerpo", typeof(string));
            dt.Columns.Add("Estado", typeof(string));
            dt.Columns.Add("Usuario", typeof(string));
            dt.Columns.Add("Fecha", typeof(DateTime));
            dt.Columns.Add("EsAutomatico", typeof(bool));
            dt.Columns.Add("TipoAutomatico", typeof(string));
            dt.Columns.Add("Origen", typeof(string));
            dt.Columns.Add("DetalleError", typeof(string));
            return dt;
        }

        private static DataTable FusionarVentanaMensajes(DataTable chat, DataTable auto, int take)
        {
            var filas = new List<DataRow>(chat.Rows.Count + auto.Rows.Count);
            foreach (DataRow row in chat.Rows)
                filas.Add(row);
            foreach (DataRow row in auto.Rows)
                filas.Add(row);

            filas.Sort(static (a, b) =>
            {
                DateTime fa = a["Fecha"] == DBNull.Value ? DateTime.MinValue : Convert.ToDateTime(a["Fecha"]);
                DateTime fb = b["Fecha"] == DBNull.Value ? DateTime.MinValue : Convert.ToDateTime(b["Fecha"]);
                int cmp = fb.CompareTo(fa);
                if (cmp != 0)
                    return cmp;

                long ida = a["Id"] == DBNull.Value ? 0L : Convert.ToInt64(a["Id"]);
                long idb = b["Id"] == DBNull.Value ? 0L : Convert.ToInt64(b["Id"]);
                return idb.CompareTo(ida);
            });

            if (filas.Count > take)
                filas = filas.GetRange(0, take);

            filas.Sort(static (a, b) =>
            {
                DateTime fa = a["Fecha"] == DBNull.Value ? DateTime.MinValue : Convert.ToDateTime(a["Fecha"]);
                DateTime fb = b["Fecha"] == DBNull.Value ? DateTime.MinValue : Convert.ToDateTime(b["Fecha"]);
                int cmp = fa.CompareTo(fb);
                if (cmp != 0)
                    return cmp;

                long ida = a["Id"] == DBNull.Value ? 0L : Convert.ToInt64(a["Id"]);
                long idb = b["Id"] == DBNull.Value ? 0L : Convert.ToInt64(b["Id"]);
                return ida.CompareTo(idb);
            });

            DataTable resultado = CrearTablaMensajesVacia();
            foreach (DataRow src in filas)
            {
                DataRow dest = resultado.NewRow();
                dest["Id"] = src["Id"];
                dest["ClienteId"] = src["ClienteId"];
                dest["Direccion"] = src["Direccion"];
                dest["Cuerpo"] = src["Cuerpo"];
                dest["Estado"] = src["Estado"];
                dest["Usuario"] = src["Usuario"];
                dest["Fecha"] = src["Fecha"];
                dest["EsAutomatico"] = src["EsAutomatico"];
                dest["TipoAutomatico"] = src["TipoAutomatico"];
                dest["Origen"] = src["Origen"];
                dest["DetalleError"] = src["DetalleError"];
                resultado.Rows.Add(dest);
            }

            return resultado;
        }

        public int ContarMensajesCliente(int clienteId)
        {
            EnsureSchema();

            string query = @"
SELECT
    (SELECT COUNT(1) FROM dbo.ChatMensajes WITH (NOLOCK) WHERE ClienteId = @ClienteId)
  + (SELECT COUNT(1) FROM dbo.RegistroMensajes WITH (NOLOCK)
     WHERE ClienteId = @ClienteId
       AND Estado IN (N'ENVIADO', N'ERROR', N'PENDIENTE'));";

            SqlParameter[] parametros = { new SqlParameter("@ClienteId", clienteId) };
            object? result = db.ExecuteScalar(query, parametros, ChatReadTimeoutSeconds);
            return Convert.ToInt32(result);
        }

        public int ObtenerMaxIdChatCliente(int clienteId)
        {
            EnsureSchema();

            string query = @"
SELECT ISNULL(MAX(Id), 0)
FROM dbo.ChatMensajes WITH (NOLOCK)
WHERE ClienteId = @ClienteId;";

            SqlParameter[] parametros = { new SqlParameter("@ClienteId", clienteId) };
            object? result = db.ExecuteScalar(query, parametros, ChatReadTimeoutSeconds);
            return Convert.ToInt32(result);
        }

        public int InsertarMensaje(
            int clienteId,
            string direccion,
            string cuerpo,
            string estado,
            string? usuario,
            string? twilioSid = null,
            string? detalleError = null,
            string? origen = null,
            string? contentSid = null)
        {
            EnsureSchema();

            string query = @"
INSERT INTO dbo.ChatMensajes
    (ClienteId, Direccion, Cuerpo, Estado, TwilioMessageSid, Usuario, DetalleError, Origen, ContentSid)
OUTPUT INSERTED.Id
VALUES
    (@ClienteId, @Direccion, @Cuerpo, @Estado, @TwilioSid, @Usuario, @DetalleError, @Origen, @ContentSid);";

            SqlParameter[] parametros =
            {
                new SqlParameter("@ClienteId", clienteId),
                new SqlParameter("@Direccion", direccion),
                new SqlParameter("@Cuerpo", cuerpo),
                new SqlParameter("@Estado", estado),
                new SqlParameter("@TwilioSid", (object?)twilioSid ?? DBNull.Value),
                new SqlParameter("@Usuario", (object?)usuario ?? DBNull.Value),
                new SqlParameter("@DetalleError", (object?)detalleError ?? DBNull.Value),
                new SqlParameter("@Origen", (object?)origen ?? DBNull.Value),
                new SqlParameter("@ContentSid", (object?)contentSid ?? DBNull.Value)
            };

            object? result = db.ExecuteScalar(query, parametros);
            return Convert.ToInt32(result);
        }

        public void ActualizarEstadoMensaje(
            int mensajeId,
            string estado,
            string? twilioSid,
            string? detalleError,
            string? contentSid = null)
        {
            EnsureSchema();

            string query = @"
UPDATE dbo.ChatMensajes
SET Estado = @Estado,
    TwilioMessageSid = COALESCE(@TwilioSid, TwilioMessageSid),
    ContentSid = COALESCE(@ContentSid, ContentSid),
    DetalleError = @DetalleError
WHERE Id = @Id;";

            SqlParameter[] parametros =
            {
                new SqlParameter("@Id", mensajeId),
                new SqlParameter("@Estado", estado),
                new SqlParameter("@TwilioSid", (object?)twilioSid ?? DBNull.Value),
                new SqlParameter("@ContentSid", (object?)contentSid ?? DBNull.Value),
                new SqlParameter("@DetalleError", (object?)detalleError ?? DBNull.Value)
            };

            db.ExecuteNonQuery(query, parametros);
        }

        public int ObtenerHuellaEstados(int clienteId)
        {
            EnsureSchema();

            // Huella liviana: evita CHECKSUM_AGG + BINARY_CHECKSUM sobre todo el hilo.
            string query = @"
SELECT
    ISNULL(COUNT_BIG(1), 0)
  + ISNULL(SUM(CASE Estado
        WHEN N'ENVIADO' THEN 1
        WHEN N'ENTREGADO' THEN 3
        WHEN N'LEIDO' THEN 7
        WHEN N'FALLIDO' THEN 11
        WHEN N'ERROR' THEN 13
        ELSE 17
    END), 0)
  + ISNULL(MAX(Id), 0)
FROM dbo.ChatMensajes WITH (NOLOCK)
WHERE ClienteId = @ClienteId
  AND Direccion = N'SALIDA';";

            object? result = db.ExecuteScalar(
                query,
                new[] { new SqlParameter("@ClienteId", clienteId) },
                ChatReadTimeoutSeconds);
            if (result == null || result == DBNull.Value)
                return 0;

            long huella = Convert.ToInt64(result);
            return unchecked((int)(huella % int.MaxValue));
        }

        public void MarcarEntradaLeida(int clienteId)
        {
            EnsureSchema();

            string query = @"
UPDATE dbo.ChatMensajes
SET Leido = 1
WHERE ClienteId = @ClienteId
  AND Direccion = N'ENTRADA'
  AND Leido = 0;";

            SqlParameter[] parametros = { new SqlParameter("@ClienteId", clienteId) };
            db.ExecuteNonQuery(query, parametros);
        }

        public int ContarEntradaNoLeida(int clienteId)
        {
            EnsureSchema();

            string query = @"
SELECT COUNT(1)
FROM dbo.ChatMensajes WITH (NOLOCK)
WHERE ClienteId = @ClienteId
  AND Direccion = N'ENTRADA'
  AND Leido = 0;";

            SqlParameter[] parametros = { new SqlParameter("@ClienteId", clienteId) };
            object? result = db.ExecuteScalar(query, parametros, ChatReadTimeoutSeconds);
            return Convert.ToInt32(result);
        }

        public int ContarTotalEntradaNoLeida()
        {
            EnsureSchema();

            string query = @"
SELECT COUNT(1)
FROM dbo.ChatMensajes WITH (NOLOCK)
WHERE Direccion = N'ENTRADA'
  AND Leido = 0;";

            object? result = db.ExecuteScalar(query, null, ChatReadTimeoutSeconds);
            return Convert.ToInt32(result);
        }

        public int ObtenerMaxIdEntrada()
        {
            EnsureSchema();

            string query = @"
SELECT ISNULL(MAX(Id), 0)
FROM dbo.ChatMensajes WITH (NOLOCK)
WHERE Direccion = N'ENTRADA';";

            object? result = db.ExecuteScalar(query, null, ChatReadTimeoutSeconds);
            return Convert.ToInt32(result);
        }

        public DataTable ListarEntradasDesdeId(int ultimoId)
        {
            EnsureSchema();

            string query = @"
SELECT
    cm.Id AS MensajeId,
    cm.ClienteId,
    c.Nombre AS ClienteNombre,
    cm.Cuerpo,
    cm.Fecha
FROM dbo.ChatMensajes cm WITH (NOLOCK)
INNER JOIN dbo.Clientes c WITH (NOLOCK) ON c.ID = cm.ClienteId
WHERE cm.Direccion = N'ENTRADA'
  AND cm.Id > @UltimoId
ORDER BY cm.Id ASC;";

            SqlParameter[] parametros = { new SqlParameter("@UltimoId", ultimoId) };
            return db.ExecuteQuery(query, parametros, ChatReadTimeoutSeconds);
        }

        public bool ExistePorTwilioSid(string messageSid)
        {
            if (string.IsNullOrWhiteSpace(messageSid))
                return false;

            EnsureSchema();

            string query = @"
SELECT CASE WHEN EXISTS (
    SELECT 1 FROM dbo.ChatMensajes WITH (NOLOCK) WHERE TwilioMessageSid = @Sid
) THEN 1 ELSE 0 END;";

            SqlParameter[] parametros = { new SqlParameter("@Sid", messageSid.Trim()) };
            object? result = db.ExecuteScalar(query, parametros, ChatReadTimeoutSeconds);
            return Convert.ToInt32(result) == 1;
        }

        public DateTime? ObtenerUltimaEntrada(int clienteId)
        {
            EnsureSchema();

            string query = @"
SELECT MAX(Fecha)
FROM dbo.ChatMensajes WITH (NOLOCK)
WHERE ClienteId = @ClienteId
  AND Direccion = N'ENTRADA';";

            object? result = db.ExecuteScalar(
                query,
                new[] { new SqlParameter("@ClienteId", clienteId) },
                ChatReadTimeoutSeconds);
            if (result == null || result == DBNull.Value)
                return null;

            return Convert.ToDateTime(result);
        }

        public string? ObtenerEstadoPorTwilioSid(string messageSid)
        {
            if (string.IsNullOrWhiteSpace(messageSid))
                return null;

            EnsureSchema();

            string query = @"
SELECT TOP 1 Estado
FROM dbo.ChatMensajes WITH (NOLOCK)
WHERE TwilioMessageSid = @Sid;";

            object? result = db.ExecuteScalar(
                query,
                new[] { new SqlParameter("@Sid", messageSid.Trim()) },
                ChatReadTimeoutSeconds);
            return result == null || result == DBNull.Value ? null : result.ToString();
        }

        public void ActualizarEstadoPorTwilioSid(string messageSid, string estado, string? detalleError)
        {
            EnsureSchema();

            string query = @"
UPDATE dbo.ChatMensajes
SET Estado = @Estado,
    DetalleError = @DetalleError
WHERE TwilioMessageSid = @Sid;";

            SqlParameter[] parametros =
            {
                new SqlParameter("@Sid", messageSid.Trim()),
                new SqlParameter("@Estado", estado),
                new SqlParameter("@DetalleError", (object?)detalleError ?? DBNull.Value)
            };
            db.ExecuteNonQuery(query, parametros);
        }

        public DataTable ObtenerResumenMiembro(int clienteId)
        {
            EnsureSchema();

            string query = @"
SELECT
    c.ID AS ClienteId,
    c.Nombre,
    ISNULL(c.Telefono, N'') AS Telefono,
    (
        SELECT TOP 1 ISNULL(p.Nombre, N'')
        FROM dbo.Membresias m WITH (NOLOCK)
        LEFT JOIN dbo.Planes p WITH (NOLOCK) ON p.Id = m.PlanId
        WHERE m.ClienteId = c.ID
        ORDER BY m.Id DESC
    ) AS [Plan],
    (
        SELECT TOP 1 m.FechaFin
        FROM dbo.Membresias m WITH (NOLOCK)
        WHERE m.ClienteId = c.ID
        ORDER BY m.Id DESC
    ) AS FechaFin,
    (
        SELECT ISNULL(SUM(d.Saldo), 0)
        FROM dbo.Deudas d WITH (NOLOCK)
        WHERE d.ClienteId = c.ID
          AND d.Estado = N'ACTIVA'
          AND d.Saldo > 0
    ) AS SaldoDeuda
FROM dbo.Clientes c WITH (NOLOCK)
WHERE c.ID = @ClienteId;";

            return db.ExecuteQuery(
                query,
                new[] { new SqlParameter("@ClienteId", clienteId) },
                ChatReadTimeoutSeconds);
        }

        /// <summary>
        /// Stub de conversación para abrir un hilo nuevo (miembro con teléfono sin historial).
        /// </summary>
        public DataTable ObtenerConversacionStub(int clienteId)
        {
            EnsureSchema();

            string query = @"
SELECT
    c.ID AS ClienteId,
    c.Nombre,
    ISNULL(c.Telefono, N'') AS Telefono,
    CAST(NULL AS NVARCHAR(MAX)) AS UltimoMensaje,
    CAST(NULL AS DATETIME2) AS UltimaFecha,
    CAST(0 AS INT) AS NoLeidos
FROM dbo.Clientes c WITH (NOLOCK)
WHERE c.ID = @ClienteId
  AND c.Telefono IS NOT NULL
  AND LTRIM(RTRIM(c.Telefono)) <> N'';";

            return db.ExecuteQuery(
                query,
                new[] { new SqlParameter("@ClienteId", clienteId) },
                ChatReadTimeoutSeconds);
        }
    }
}
