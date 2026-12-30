using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using BLL;

namespace UI.WebBridge
{
    /// <summary>
    /// Cuando MFFITNESS abre, recoge la cola de la web y la guarda en el software.
    /// Así el alta no depende de un puente aparte.
    /// </summary>
    internal static class WebBridgeSync
    {
        private static readonly object Sync = new();
        private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(20) };
        private static Thread? _thread;
        private static int _apagado;

        public static void Start()
        {
            lock (Sync)
            {
                if (_thread != null) return;
                _apagado = 0;
                _thread = new Thread(Correr)
                {
                    IsBackground = true,
                    Name = "MFFITNESS-WebBridgeSync",
                };
                _thread.Start();
            }
        }

        public static void Stop()
        {
            Interlocked.Exchange(ref _apagado, 1);
        }

        private static void Correr()
        {
            while (_apagado == 0)
            {
                try
                {
                    RecogerNube();
                    VaciarColaLocal();
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"WebBridgeSync: {ex.Message}");
                }
                Thread.Sleep(3000);
            }
        }

        private static void RecogerNube()
        {
            string? raw = Pedir("GET", "/api/bridge/sync/pull", null);
            if (string.IsNullOrWhiteSpace(raw)) return;
            using var doc = JsonDocument.Parse(raw);
            if (!doc.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array) return;

            var orden = new List<JsonElement>();
            foreach (var item in items.EnumerateArray()) orden.Add(item);
            orden.Sort((a, b) => Orden(Texto(a, "kind")).CompareTo(Orden(Texto(b, "kind"))));

            foreach (var item in orden)
            {
                string id = Texto(item, "id");
                string kind = Texto(item, "kind");
                string body = item.TryGetProperty("body", out var bodyEl) ? bodyEl.GetRawText() : "{}";
                try
                {
                    Aplicar(kind, body);
                    Confirmar(id, "done", "", true);
                    MarcarColaLocal(kind, body, "done", "");
                }
                catch (Exception ex)
                {
                    bool espera = Espera(kind, ex.Message);
                    Confirmar(id, espera ? "pending" : "error", ex.Message, false);
                    MarcarColaLocal(kind, body, espera ? "pending" : "error", ex.Message);
                }
            }
        }

        private static void VaciarColaLocal()
        {
            string file = ColaLocal();
            if (!File.Exists(file)) return;

            using var doc = JsonDocument.Parse(File.ReadAllText(file));
            if (!doc.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array) return;

            var pendientes = new List<JsonElement>();
            foreach (var item in items.EnumerateArray())
            {
                if (Texto(item, "status") == "pending") pendientes.Add(item);
            }
            pendientes.Sort((a, b) => Orden(Texto(a, "kind")).CompareTo(Orden(Texto(b, "kind"))));

            foreach (var item in pendientes)
            {
                string kind = Texto(item, "kind");
                if (!item.TryGetProperty("body", out var bodyEl) || bodyEl.ValueKind == JsonValueKind.Null) continue;
                string body = bodyEl.GetRawText();
                try
                {
                    Aplicar(kind, body);
                    MarcarColaLocal(kind, body, "done", "");
                }
                catch (Exception ex)
                {
                    bool espera = Espera(kind, ex.Message);
                    MarcarColaLocal(kind, body, espera ? "pending" : "error", ex.Message);
                }
            }
        }

        private static void Aplicar(string kind, string body)
        {
            if (kind == "client")
            {
                var solicitud = JsonSerializer.Deserialize<AltaClienteWebSolicitud>(body, JsonOpts())
                    ?? throw new Exception("La ficha del cliente llegó vacía.");
                var resultado = new AltaClienteWebBLL().Guardar(solicitud);
                if (!resultado.Ok) throw new Exception(resultado.Mensaje);
                if (!new WebBridgeBLL().Registrado(solicitud.Telefono))
                    throw new Exception("El software respondió, pero el cliente todavía no aparece.");
                return;
            }

            if (kind == "contact")
            {
                using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
                string nombre = Texto(doc.RootElement, "nombre");
                string telefono = Texto(doc.RootElement, "telefono");
                var resultado = new ContactoWebBLL().Guardar(nombre, telefono);
                if (!resultado.Ok) throw new Exception(resultado.Mensaje);
                return;
            }

            if (kind == "payment")
            {
                if (!new CajaBLL().ObtenerEstadoCaja())
                    throw new Exception("Espera a que abras la caja en MFFITNESS.");
                var solicitud = JsonSerializer.Deserialize<PagoWebSolicitud>(body, JsonOpts())
                    ?? throw new Exception("El pago de la web llegó vacío.");
                var pago = new PagoWebBLL();
                var resultado = pago.Aplicar(solicitud);
                if (!resultado.Ok) throw new Exception(string.IsNullOrWhiteSpace(resultado.Mensaje)
                    ? "El software no pudo registrar la membresía."
                    : resultado.Mensaje);
                if (!pago.RegistradoEnEstaBase(solicitud.PurchaseId, solicitud.Telefono))
                    throw new Exception("El software respondió, pero la membresía todavía no aparece en esta base.");
                return;
            }

            throw new Exception("La cola trajo un movimiento desconocido.");
        }

        private static bool Espera(string kind, string message)
        {
            string text = message ?? "";
            if (text.Contains("caja", StringComparison.OrdinalIgnoreCase)) return true;
            if (text.Contains("todavía no aparece", StringComparison.OrdinalIgnoreCase)) return true;
            if (kind == "payment" && text.Contains("no está en el software", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private static void Confirmar(string id, string status, string error, bool verified)
        {
            if (string.IsNullOrWhiteSpace(id)) return;
            string payload = JsonSerializer.Serialize(new { id, status, error, verified }, JsonOpts());
            Pedir("POST", "/api/bridge/sync/ack", payload);
        }

        private static void MarcarColaLocal(string kind, string body, string status, string error)
        {
            string file = ColaLocal();
            if (!File.Exists(file)) return;
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(file));
                if (!doc.RootElement.TryGetProperty("items", out var items) || items.ValueKind != JsonValueKind.Array) return;
                string phone = TelefonoDe(body);
                string purchaseId = TextoJson(body, "purchaseId");
                var next = new List<Dictionary<string, object?>>();
                foreach (var item in items.EnumerateArray())
                {
                    var row = JsonSerializer.Deserialize<Dictionary<string, object?>>(item.GetRawText(), JsonOpts())
                        ?? new Dictionary<string, object?>();
                    bool mismo = Texto(item, "kind") == kind
                        && Texto(item, "status") == "pending"
                        && (kind == "payment"
                            ? Texto(item, "purchaseId") == purchaseId
                            : SoloDigitos(Texto(item, "phone")) == phone);
                    if (mismo)
                    {
                        row["status"] = status;
                        row["verified"] = status == "done";
                        row["error"] = error ?? "";
                        if (status == "done")
                        {
                            row["appliedAt"] = DateTime.UtcNow.ToString("o");
                            row["body"] = null;
                        }
                    }
                    next.Add(row);
                }
                string tmp = file + ".sync.tmp";
                File.WriteAllText(tmp, JsonSerializer.Serialize(new { items = next }, new JsonSerializerOptions { WriteIndented = true }));
                File.Copy(tmp, file, true);
                File.Delete(tmp);
            }
            catch
            {
                /* La cola local se vuelve a intentar en el siguiente ciclo. */
            }
        }

        private static string ColaLocal() => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "MFFITNESS",
            "web-bridge-queue.json");

        private static string? Pedir(string method, string path, string? body)
        {
            string origen = (Environment.GetEnvironmentVariable("MF_GYM_SYNC_URL") ?? "https://mffitness.app").TrimEnd('/');
            string admin = (Environment.GetEnvironmentVariable("MF_ADMIN_CODE") ?? "MFFITNESSADMIN").Trim();
            using var req = new HttpRequestMessage(new HttpMethod(method), origen + path);
            req.Headers.TryAddWithoutValidation("X-MF-Admin", admin);
            if (body != null) req.Content = new StringContent(body, Encoding.UTF8, "application/json");
            using var res = Http.Send(req);
            if (!res.IsSuccessStatusCode) return null;
            return res.Content.ReadAsStringAsync().GetAwaiter().GetResult();
        }

        private static int Orden(string kind) => kind == "client" ? 0 : kind == "contact" ? 1 : 2;

        private static string Texto(JsonElement item, string name)
        {
            if (!item.TryGetProperty(name, out var value)) return "";
            return value.ValueKind == JsonValueKind.String ? value.GetString() ?? "" : value.ToString();
        }

        private static string TextoJson(string body, string name)
        {
            try
            {
                using var doc = JsonDocument.Parse(string.IsNullOrWhiteSpace(body) ? "{}" : body);
                return Texto(doc.RootElement, name);
            }
            catch
            {
                return "";
            }
        }

        private static string TelefonoDe(string body) => SoloDigitos(TextoJson(body, "telefono"));

        private static string SoloDigitos(string value)
        {
            var chars = new List<char>();
            foreach (char c in value ?? "")
            {
                if (char.IsDigit(c)) chars.Add(c);
            }
            string digits = new string(chars.ToArray());
            return digits.Length > 10 ? digits[^10..] : digits;
        }

        private static JsonSerializerOptions JsonOpts() => new()
        {
            PropertyNameCaseInsensitive = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        };
    }
}
