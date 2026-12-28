using System;
using System.Collections.Generic;
using System.Data;
using System.Globalization;
using System.IO;
using System.Text.Json;
using BLL.Facturas;
using CORE;
using DL;

namespace BLL
{
    public sealed class PagoWebSolicitud
    {
        public string PurchaseId { get; set; } = "";
        public string Nombre { get; set; } = "";
        public string Telefono { get; set; } = "";
        public string PlanId { get; set; } = "";
        public string Concepto { get; set; } = "";
        public decimal Monto { get; set; }
        public string Metodo { get; set; } = "";
        public string Usuario { get; set; } = "";
        /// <summary>1 principiante, 2 intermedio, 3 avanzado. Solo abdomen y glúteos.</summary>
        public int? Calificacion { get; set; }
    }

    public sealed class PagoWebResultado
    {
        public bool Ok { get; set; }
        public bool YaAplicado { get; set; }
        public int ClienteId { get; set; }
        public string Cliente { get; set; } = "";
        public string Plan { get; set; } = "";
        public string Accion { get; set; } = "";
        public int? MembresiaId { get; set; }
        public int? PagoId { get; set; }
        public bool FacturaPdf { get; set; }
        public bool FacturaEnviada { get; set; }
        public string FacturaDetalle { get; set; } = "";
        public string Mensaje { get; set; } = "";
        public string Calificacion { get; set; } = "";
    }

    /// <summary>
    /// Registra en el POS un pago de plan ya aprobado en la web.
    /// Usa las mismas operaciones de membresía y renovación del programa.
    /// </summary>
    public class PagoWebBLL
    {
        private static readonly object Sync = new();
        private readonly WebBridgeDAL bridgeDal = new WebBridgeDAL();
        private readonly ClienteDAL clienteDal = new ClienteDAL();
        private readonly MembresiaBLL membresiaBll = new MembresiaBLL();
        private readonly RenovacionBLL renovacionBll = new RenovacionBLL();
        private readonly CajaBLL cajaBll = new CajaBLL();
        private readonly PagoDAL pagoDal = new PagoDAL();
        private readonly MensajeAutomaticoDAL mensajeDal = new MensajeAutomaticoDAL();

        public PagoWebResultado Aplicar(PagoWebSolicitud solicitud)
        {
            if (solicitud == null) throw new Exception("Falta el pago de la web.");
            string purchaseId = (solicitud.PurchaseId ?? "").Trim();
            if (purchaseId.Length < 8) throw new Exception("El pago de la web no tiene identificador.");

            string telefono = (solicitud.Telefono ?? "").Trim();
            if (telefono.Length < 10) throw new Exception("El pago de la web no tiene un teléfono válido.");

            if (solicitud.Monto <= 0) throw new Exception("El monto del pago web debe ser mayor a 0.");

            string planNombre = NombrePlanSoftware(solicitud.PlanId, solicitud.Concepto);
            DataRow plan = bridgeDal.PlanPorNombre(planNombre)
                ?? throw new Exception($"El software no tiene el plan {planNombre}.");
            int planId = Convert.ToInt32(plan["Id"]);

            lock (Sync)
            {
                PagoWebResultado? previo = LeerAplicado(purchaseId);
                if (previo != null)
                {
                    previo.Ok = true;
                    previo.YaAplicado = true;
                    if (string.IsNullOrWhiteSpace(previo.Calificacion))
                        previo.Calificacion = TextoCalificacion(solicitud.Calificacion);
                    CompletarFacturaDelPlan(previo);
                    previo.Mensaje = MensajeConFactura(
                        "Este pago de la web ya estaba registrado en el software.",
                        previo);
                    GuardarAplicado(purchaseId, previo);
                    return previo;
                }

                DataRow? cliente = clienteDal.ObtenerClientePorTelefono(telefono);
                if (cliente == null)
                    throw new Exception("Ese teléfono no está en el software. Crea el miembro en el POS y vuelve a aprobar.");

                if (!cajaBll.ObtenerEstadoCaja())
                    throw new Exception("Abre la caja del software para registrar el pago de la web.");

                int clienteId = Convert.ToInt32(cliente["Id"]);
                string nombreCliente = cliente["Nombre"]?.ToString() ?? solicitud.Nombre;
                string metodo = "Transferencia";
                string usuario = string.IsNullOrWhiteSpace(solicitud.Usuario) ? "ADMIN" : solicitud.Usuario.Trim();
                string calificacion = TextoCalificacion(solicitud.Calificacion);
                string concepto = calificacion.Length == 0
                    ? $"Pago web {planNombre}"
                    : $"Pago web {planNombre} · {calificacion}";

                bool renovar = membresiaBll.TieneMembresiaActiva(clienteId)
                    || membresiaBll.ClienteElegibleParaRenovacion(clienteId);

                int? membresiaId;
                int? pagoId;
                string accion;
                if (renovar)
                {
                    var renovacion = renovacionBll.RenovarClienteConResultado(
                        clienteId, planId, solicitud.Monto, usuario, concepto, metodo);
                    membresiaId = renovacion.MembresiaId;
                    pagoId = renovacion.PagoId;
                    accion = "renovacion";
                }
                else
                {
                    var pago = membresiaBll.PagarMembresiaCompleta(
                        clienteId, planId, solicitud.Monto, null, metodo, concepto, usuario);
                    membresiaId = pago.MembresiaId;
                    pagoId = pago.PagoId;
                    accion = "membresia";
                }

                var resultado = new PagoWebResultado
                {
                    Ok = true,
                    ClienteId = clienteId,
                    Cliente = nombreCliente,
                    Plan = planNombre,
                    Accion = accion,
                    MembresiaId = membresiaId,
                    PagoId = pagoId,
                    Calificacion = calificacion,
                    Mensaje = $"Pago registrado en el software como {planNombre}.",
                };
                GuardarAplicado(purchaseId, resultado);
                CompletarFacturaDelPlan(resultado);
                resultado.Mensaje = MensajeConFactura(resultado.Mensaje, resultado);
                GuardarAplicado(purchaseId, resultado);
                return resultado;
            }
        }

        /// <summary>
        /// El cobro del POS genera la factura y el aviso del miembro después de guardar el pago.
        /// El pago web usa el mismo cierre, sin volver a cobrar si el pago ya estaba aplicado.
        /// </summary>
        private void CompletarFacturaDelPlan(PagoWebResultado resultado)
        {
            try
            {
                int pagoId = resultado.PagoId ?? 0;
                int clienteId = resultado.ClienteId;
                if (pagoId <= 0 || clienteId <= 0)
                {
                    resultado.FacturaDetalle = "El pago quedó en el software, pero no hay identificador para la factura.";
                    return;
                }

                if (clienteDal.ObtenerClientePorId(clienteId) == null)
                {
                    resultado.FacturaDetalle = "El miembro de este pago ya no está en el software.";
                    return;
                }

                DataRow? pago = pagoDal.ObtenerPagoPorId(pagoId);
                if (pago == null || Convert.ToInt32(pago["ClienteId"]) != clienteId)
                {
                    resultado.FacturaDetalle = "No encontré el pago del software para emitir la factura.";
                    return;
                }

                DateTime fechaPago = Convert.ToDateTime(pago["FechaPago"]);
                DateTime fechaVence = pago["FechaVencimiento"] == DBNull.Value
                    ? fechaPago
                    : Convert.ToDateTime(pago["FechaVencimiento"]);
                decimal monto = Convert.ToDecimal(pago["Monto"]);
                string metodo = pago["MetodoPago"]?.ToString()?.Trim() ?? "Transferencia";
                if (metodo.Length == 0) metodo = "Transferencia";
                string plan = string.IsNullOrWhiteSpace(resultado.Plan) ? "Membresia" : resultado.Plan.Trim();
                string nota = string.IsNullOrWhiteSpace(resultado.Calificacion) ? "" : resultado.Calificacion.Trim();

                string? ruta = FacturaStorage.ResolverRutaFacturaExistente(pagoId);
                if (string.IsNullOrWhiteSpace(ruta) || FacturaStorage.FacturaPdfDesactualizada(pagoId, fechaPago) || nota.Length > 0)
                {
                    ruta = FacturaMembresiaPdfGenerator.GenerarDesdePago(
                        clienteId,
                        plan,
                        monto,
                        fechaVence,
                        metodo,
                        pagoId,
                        notaExtra: nota.Length > 0 ? nota : null);
                }

                resultado.FacturaPdf = !string.IsNullOrWhiteSpace(ruta) && File.Exists(ruta);
                if (!resultado.FacturaPdf)
                {
                    resultado.FacturaDetalle = "No se generó el PDF de la factura del plan.";
                    return;
                }

                bool yaEnviada = mensajeDal.ObtenerUltimaFechaEnvio(clienteId, "FACTURA_MEMBRESIA", pagoId) != null;
                if (!yaEnviada)
                {
                    resultado.FacturaDetalle = membresiaBll.EnviarWhatsAppTrasPagoMembresia(
                        clienteId,
                        0,
                        monto,
                        fechaPago,
                        fechaVence,
                        metodo,
                        pagoId,
                        nombrePlanOverride: plan,
                        notaExtra: nota.Length > 0 ? nota : null);
                    yaEnviada = mensajeDal.ObtenerUltimaFechaEnvio(clienteId, "FACTURA_MEMBRESIA", pagoId) != null
                        || mensajeDal.ObtenerUltimaFechaEnvio(clienteId, "PAGO_MEMBRESIA", pagoId) != null;
                }
                else
                {
                    resultado.FacturaDetalle = "La factura de este pago ya estaba enviada al miembro.";
                }

                resultado.FacturaEnviada = yaEnviada;
            }
            catch (Exception ex)
            {
                resultado.FacturaDetalle = ex.Message;
            }
        }

        private static string MensajeConFactura(string baseMensaje, PagoWebResultado resultado)
        {
            if (resultado.FacturaEnviada)
                return $"{baseMensaje} La factura del plan salió al miembro.";
            if (resultado.FacturaPdf)
                return $"{baseMensaje} La factura del plan quedó generada. {resultado.FacturaDetalle}".Trim();
            if (!string.IsNullOrWhiteSpace(resultado.FacturaDetalle))
                return $"{baseMensaje} La factura del plan no salió: {resultado.FacturaDetalle}";
            return baseMensaje;
        }

        /// <summary>Texto de la calificación que queda en el pago, el aviso y la factura.</summary>
        public static string TextoCalificacion(int? nivel)
        {
            return nivel switch
            {
                1 => "Calificación: Nivel 1 · Principiante. Preparación física.",
                2 => "Calificación: Nivel 2 · Intermedio. Evaluación de capacidad.",
                3 => "Calificación: Nivel 3 · Avanzado. Posible ingreso al programa.",
                _ => "",
            };
        }

        public static string NombrePlanSoftware(string planId, string concepto)
        {
            string id = (planId ?? "").Trim().ToLowerInvariant();
            string tipo = (concepto ?? "").Trim().ToLowerInvariant();
            return id switch
            {
                "premium" => "PREMIUM",
                "pro" => "PRO",
                "plan-ma" when tipo == "inscripcion" => "M-A",
                "plan-ma" => "MENSUALIDAD",
                "plan-3x" => "3x",
                "plan-2x" => "2X",
                "abdomen-plano" => "ABDOMEN PLANO",
                "gluteos-grandes" => "GLUTEOS GRANDE",
                _ => throw new Exception("Ese plan de la web no está enlazado con el software."),
            };
        }

        private static string RutaArchivo()
        {
            string dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "MFFITNESS");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "web-pagos-aplicados.json");
        }

        private static PagoWebResultado? LeerAplicado(string purchaseId)
        {
            string path = RutaArchivo();
            if (!File.Exists(path)) return null;
            var mapa = JsonSerializer.Deserialize<Dictionary<string, PagoWebResultado>>(File.ReadAllText(path));
            if (mapa != null && mapa.TryGetValue(purchaseId, out var previo)) return previo;
            return null;
        }

        private static void GuardarAplicado(string purchaseId, PagoWebResultado resultado)
        {
            string path = RutaArchivo();
            Dictionary<string, PagoWebResultado> mapa = new();
            if (File.Exists(path))
            {
                mapa = JsonSerializer.Deserialize<Dictionary<string, PagoWebResultado>>(File.ReadAllText(path))
                    ?? new Dictionary<string, PagoWebResultado>();
            }
            mapa[purchaseId] = resultado;
            File.WriteAllText(path, JsonSerializer.Serialize(mapa));
        }
    }

    public class WebBridgeBLL
    {
        private readonly WebBridgeDAL dal = new WebBridgeDAL();

        public Dictionary<string, object?> Salud(bool puedeCobrar)
        {
            DataTable dt = dal.Salud();
            DataRow row = dt.Rows[0];
            return new Dictionary<string, object?>
            {
                ["ok"] = true,
                ["soloLectura"] = !puedeCobrar,
                ["puedeCobrar"] = puedeCobrar,
                ["puedeRegistrar"] = puedeCobrar,
                ["origen"] = puedeCobrar ? "POS" : "puente",
                ["base"] = row["base"]?.ToString(),
                ["esquema"] = ToInt(row["esquema"]),
                ["clientes"] = ToInt(row["clientes"]),
                ["membresiasActivas"] = ToInt(row["membresiasActivas"]),
                ["deudasActivas"] = ToInt(row["deudasActivas"]),
                ["saldoDeudas"] = ToDecimal(row["saldoDeudas"]),
                ["pagos"] = ToInt(row["pagos"]),
                ["productos"] = ToInt(row["productos"]),
                ["caja"] = row["caja"] == DBNull.Value ? null : row["caja"]?.ToString(),
            };
        }

        public bool Registrado(string? telefono) => dal.ClienteRegistrado(telefono ?? "");
        public List<Dictionary<string, object?>> Planes() => Tabla(dal.Planes());
        public List<Dictionary<string, object?>> Miembros(string? busqueda) => Tabla(dal.Miembros(busqueda));
        public List<Dictionary<string, object?>> Deudas() => Tabla(dal.DeudasActivas());
        public List<Dictionary<string, object?>> Pagos() => Tabla(dal.PagosRecientes());

        private static List<Dictionary<string, object?>> Tabla(DataTable dt)
        {
            var list = new List<Dictionary<string, object?>>();
            foreach (DataRow row in dt.Rows)
            {
                var item = new Dictionary<string, object?>();
                foreach (DataColumn col in dt.Columns)
                    item[col.ColumnName] = Valor(row[col]);
                list.Add(item);
            }
            return list;
        }

        private static object? Valor(object value)
        {
            if (value == null || value == DBNull.Value) return null;
            if (value is bool or byte or short or int or long or float or double or decimal) return value;
            if (value is DateTime date) return date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            return value.ToString();
        }

        private static int ToInt(object value) => value == DBNull.Value ? 0 : Convert.ToInt32(value);
        private static decimal ToDecimal(object value) => value == DBNull.Value ? 0 : Convert.ToDecimal(value);
    }
}
