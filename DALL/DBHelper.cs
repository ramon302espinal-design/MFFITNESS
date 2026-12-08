using System.Data;
using CORE;
using Microsoft.Data.SqlClient;

namespace DL
{
    public class DBHelper
    {
        private readonly string _connectionString;

        public string ConnectionString =>
            _connectionString ?? throw new Exception("ConnectionString no inicializado");

        public DBHelper()
        {
            // SSOT: CORE.AppConfig (appsettings + entorno). Sin hardcode de BD aquí.
            _connectionString = AppConfig.ConnectionString;
        }

        private SqlConnection CreateConnection()
        {
            return new SqlConnection(_connectionString);
        }

        public DataTable ExecuteQuery(string query, SqlParameter[]? parameters = null) =>
            ExecuteQuery(query, parameters, commandTimeoutSeconds: 30);

        public DataTable ExecuteQuery(string query, SqlParameter[]? parameters, int commandTimeoutSeconds)
        {
            SchemaVersionDAL.EnsureBaseline(this);

            using SqlConnection conn = CreateConnection();
            using SqlCommand cmd = new SqlCommand(query, conn);
            cmd.CommandTimeout = Math.Max(1, commandTimeoutSeconds);

            if (parameters != null)
                cmd.Parameters.AddRange(parameters);

            using SqlDataAdapter da = new SqlDataAdapter(cmd);
            DataTable dt = new DataTable();

            conn.Open();
            da.Fill(dt);

            return dt;
        }

        public int ExecuteNonQuery(string query, SqlParameter[]? parameters = null) =>
            ExecuteNonQuery(query, parameters, commandTimeoutSeconds: 30);

        public int ExecuteNonQuery(string query, SqlParameter[]? parameters, int commandTimeoutSeconds)
        {
            SchemaVersionDAL.EnsureBaseline(this);

            using SqlConnection conn = CreateConnection();
            using SqlCommand cmd = new SqlCommand(query, conn);
            cmd.CommandTimeout = Math.Max(1, commandTimeoutSeconds);

            if (parameters != null)
                cmd.Parameters.AddRange(parameters);

            conn.Open();
            return cmd.ExecuteNonQuery();
        }

        public object? ExecuteScalar(string query, SqlParameter[]? parameters = null) =>
            ExecuteScalar(query, parameters, commandTimeoutSeconds: 30);

        public object? ExecuteScalar(string query, SqlParameter[]? parameters, int commandTimeoutSeconds)
        {
            SchemaVersionDAL.EnsureBaseline(this);

            using SqlConnection conn = CreateConnection();
            using SqlCommand cmd = new SqlCommand(query, conn);
            cmd.CommandTimeout = Math.Max(1, commandTimeoutSeconds);

            if (parameters != null)
                cmd.Parameters.AddRange(parameters);

            conn.Open();
            return cmd.ExecuteScalar();
        }

        internal SqlConnection GetConnection()
        {
            SchemaVersionDAL.EnsureBaseline(this);
            return CreateConnection();
        }
    }
}
