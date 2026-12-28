using System;
using System.IO;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Threading;
using BLL;

namespace UI.WebBridge
{
    /// <summary>
    /// API local del POS. Escucha solo en 127.0.0.1.
    /// La web lee miembros y, al aprobar, registra el pago con la lógica del programa.
    /// </summary>
    internal static class WebBridgeHost
    {
        private static readonly object Sync = new();
        private static HttpListener? _listener;
        private static Thread? _thread;
        private static int _apagado;

        public static void Start()
        {
            lock (Sync)
            {
                if (_thread != null) return;

                _apagado = 0;
                _thread = new Thread(Arrancar)
                {
                    IsBackground = true,
                    Name = "MFFITNESS-WebBridge",
                };
                _thread.Start();
            }
        }

        /// <summary>El puente de solo lectura puede tener el puerto. Reintenta hasta que MFFITNESS pueda escuchar.</summary>
        private static void Arrancar()
        {
            int port = 8790;
            string? configured = Environment.GetEnvironmentVariable("MF_GYM_BRIDGE_PORT");
            if (int.TryParse(configured, out int parsed) && parsed > 0) port = parsed;

            while (_apagado == 0)
            {
                try
                {
                    var listener = new HttpListener();
                    listener.Prefixes.Add($"http://127.0.0.1:{port}/");
                    listener.Start();
                    lock (Sync)
                    {
                        if (_apagado != 0)
                        {
                            try { listener.Close(); } catch { /* ignore */ }
                            return;
                        }
                        _listener = listener;
                    }
                    Escuchar();
                    return;
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"WebBridge: {ex.Message}");
                    Thread.Sleep(2000);
                }
            }
        }

        public static void Stop()
        {
            if (Interlocked.Exchange(ref _apagado, 1) != 0) return;
            lock (Sync)
            {
                try { _listener?.Stop(); } catch { /* ignore */ }
                try { _listener?.Close(); } catch { /* ignore */ }
                _listener = null;
                _thread = null;
            }
        }

        private static void Escuchar()
        {
            while (_apagado == 0)
            {
                HttpListenerContext? ctx = null;
                try
                {
                    ctx = _listener?.GetContext();
                }
                catch
                {
                    if (_apagado != 0) return;
                }

                if (ctx == null) continue;
                try { Atender(ctx); }
                catch (Exception ex)
                {
                    try { Responder(ctx.Response, 503, new { error = ex.Message }); }
                    catch { /* ignore */ }
                }
            }
        }

        private static void Atender(HttpListenerContext ctx)
        {
            var req = ctx.Request;
            var res = ctx.Response;
            string path = req.Url?.AbsolutePath ?? "/";

            if (req.HttpMethod == "OPTIONS")
            {
                res.StatusCode = 204;
                res.Close();
                return;
            }

            if (!Autorizado(req))
            {
                Responder(res, 401, new { error = "No autorizado" });
                return;
            }

            var bridge = new WebBridgeBLL();

            if (req.HttpMethod == "GET" && path == "/api/bridge/health")
            {
                Responder(res, 200, bridge.Salud(puedeCobrar: true));
                return;
            }
            if (req.HttpMethod == "GET" && path == "/api/bridge/registered")
            {
                string tel = req.QueryString["tel"] ?? "";
                Responder(res, 200, new { registered = bridge.Registrado(tel) });
                return;
            }
            if (req.HttpMethod == "GET" && path == "/api/bridge/plans")
            {
                Responder(res, 200, new { plans = bridge.Planes() });
                return;
            }
            if (req.HttpMethod == "GET" && path == "/api/bridge/members")
            {
                string? q = req.QueryString["q"];
                Responder(res, 200, new { members = bridge.Miembros(q) });
                return;
            }
            if (req.HttpMethod == "GET" && path == "/api/bridge/debts")
            {
                Responder(res, 200, new { debts = bridge.Deudas() });
                return;
            }
            if (req.HttpMethod == "GET" && path == "/api/bridge/payments")
            {
                Responder(res, 200, new { payments = bridge.Pagos() });
                return;
            }
            if (req.HttpMethod == "GET" && path == "/api/bridge/caja")
            {
                Responder(res, 200, new CajaWebBLL().Estado());
                return;
            }
            if (req.HttpMethod == "POST" && path == "/api/bridge/caja/abrir")
            {
                string body;
                using (var reader = new StreamReader(req.InputStream, req.ContentEncoding ?? Encoding.UTF8))
                    body = reader.ReadToEnd();

                using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
                decimal monto = doc.RootElement.TryGetProperty("montoInicial", out var montoEl) && montoEl.TryGetDecimal(out var leido)
                    ? leido
                    : 0;
                string usuario = doc.RootElement.TryGetProperty("usuario", out var userEl) ? userEl.GetString() ?? "" : "";
                Responder(res, 200, new CajaWebBLL().Abrir(monto, usuario));
                return;
            }
            if (req.HttpMethod == "POST" && path == "/api/bridge/contacts")
            {
                string body;
                using (var reader = new StreamReader(req.InputStream, req.ContentEncoding ?? Encoding.UTF8))
                    body = reader.ReadToEnd();

                using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
                string nombre = doc.RootElement.TryGetProperty("nombre", out var nombreEl) ? nombreEl.GetString() ?? "" : "";
                string telefono = doc.RootElement.TryGetProperty("telefono", out var telEl) ? telEl.GetString() ?? "" : "";
                Responder(res, 200, new ContactoWebBLL().Guardar(nombre, telefono));
                return;
            }
            if (req.HttpMethod == "POST" && path == "/api/bridge/clients")
            {
                string body;
                using (var reader = new StreamReader(req.InputStream, req.ContentEncoding ?? Encoding.UTF8))
                    body = reader.ReadToEnd();

                var solicitud = JsonSerializer.Deserialize<AltaClienteWebSolicitud>(body, JsonOpts())
                    ?? throw new Exception("La ficha del cliente llegó vacía.");
                var resultado = new AltaClienteWebBLL().Guardar(solicitud);
                Responder(res, 200, resultado);
                return;
            }
            if (req.HttpMethod == "POST" && path == "/api/bridge/payments/apply")
            {
                string body;
                using (var reader = new StreamReader(req.InputStream, req.ContentEncoding ?? Encoding.UTF8))
                    body = reader.ReadToEnd();

                var solicitud = JsonSerializer.Deserialize<PagoWebSolicitud>(body, JsonOpts())
                    ?? throw new Exception("El pago de la web llegó vacío.");
                var resultado = new PagoWebBLL().Aplicar(solicitud);
                Responder(res, 200, resultado);
                return;
            }

            Responder(res, 404, new { error = "Ruta del puente no encontrada." });
        }

        private static bool Autorizado(HttpListenerRequest req)
        {
            string esperado = (Environment.GetEnvironmentVariable("MF_ADMIN_CODE") ?? "MFFITNESSADMIN").Trim();
            string recibido = (req.Headers["X-MF-Admin"] ?? "").Trim();
            return recibido.Length > 0 && recibido == esperado;
        }

        private static JsonSerializerOptions JsonOpts() => new()
        {
            PropertyNameCaseInsensitive = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        };

        private static void Responder(HttpListenerResponse res, int status, object body)
        {
            byte[] bytes = JsonSerializer.SerializeToUtf8Bytes(body, JsonOpts());
            res.StatusCode = status;
            res.ContentType = "application/json; charset=utf-8";
            res.ContentLength64 = bytes.Length;
            res.OutputStream.Write(bytes, 0, bytes.Length);
            res.Close();
        }
    }
}
