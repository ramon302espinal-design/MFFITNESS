using System;
using System.Data;
using System.Diagnostics;
using System.Windows.Forms;
using BLL;
using CORE;

namespace UI.Helpers
{
    /// <summary>
    /// Abre WhatsApp del miembro con el mensaje listo para envío manual.
    /// No usa Twilio: el operador confirma y envía desde WhatsApp.
    /// </summary>
    public static class WhatsAppManualShareHelper
    {
        public static string ConstruirAvisoDeudaDesdeFila(DataRow row)
        {
            if (row == null)
                throw new ArgumentNullException(nameof(row));

            string nombre = LeerTexto(row, "Nombre");
            if (string.IsNullOrWhiteSpace(nombre))
                nombre = "Miembro";

            string plan = LeerTexto(row, "Plan");
            string concepto = FinanciamientoVentaHelper.QuitarSufijoVentaIdParaAviso(LeerTexto(row, "Concepto"));
            bool esMembresia = TieneValor(row, "MembresiaId")
                || (!string.IsNullOrWhiteSpace(plan) && !plan.Equals("N/A", StringComparison.OrdinalIgnoreCase));

            string detalle;
            if (!string.IsNullOrWhiteSpace(plan) && !plan.Equals("N/A", StringComparison.OrdinalIgnoreCase))
                detalle = "PLAN " + plan.Trim();
            else if (!string.IsNullOrWhiteSpace(concepto))
                detalle = concepto;
            else
                detalle = esMembresia ? "Membresía" : "Deuda";

            int dias = LeerEntero(row, "DiasRestantes");
            DateTime? fechaLimite = LeerFecha(row, "ProximaCuotaFecha") ?? LeerFecha(row, "FechaVencimiento");
            if (!row.Table.Columns.Contains("DiasRestantes") && fechaLimite.HasValue)
                dias = (fechaLimite.Value.Date - DateTime.Today).Days;

            decimal saldo = LeerDecimal(row, "Saldo");
            decimal falta = LeerDecimal(row, "FaltaEstaCuota");
            if (falta <= 0m)
                falta = saldo;

            string titulo = ConstruirTituloAviso(esMembresia, dias);
            string estado = ConstruirEstadoVencimiento(dias);
            string fechaTexto = fechaLimite.HasValue
                ? fechaLimite.Value.ToString("dd/MM/yyyy")
                : "N/A";

            return
                SaludoSegunHora() + Environment.NewLine +
                "Por parte de MFFITNESS GYM" + Environment.NewLine +
                titulo + Environment.NewLine +
                "──────────────────" + Environment.NewLine +
                "MIEMBRO: " + nombre.Trim() + Environment.NewLine +
                "DETALLE: " + detalle + Environment.NewLine +
                "──────────────────" + Environment.NewLine +
                "ESTADO:  " + estado + Environment.NewLine +
                "FALTA POR PAGAR: " + MonedaHelper.FormatearRd(falta) + Environment.NewLine +
                "SALDO ACTUAL: " + MonedaHelper.FormatearRd(saldo) + Environment.NewLine +
                "FECHA LIMITE:  " + fechaTexto + Environment.NewLine +
                "──────────────────" + Environment.NewLine +
                "Favor regularizar su pago a la mayor brevedad." + Environment.NewLine +
                "Gracias por preferirnos.";
        }

        public static bool TryAbrirChatWhatsApp(string? telefonoRaw, string mensaje, out string error)
        {
            error = string.Empty;

            if (string.IsNullOrWhiteSpace(mensaje))
            {
                error = "El mensaje de WhatsApp está vacío.";
                return false;
            }

            string e164 = MensajeAutomaticoBLL.NormalizarTelefono(telefonoRaw);
            if (!MensajeAutomaticoBLL.EsTelefonoValido(e164))
            {
                error = "El miembro no tiene un teléfono válido para WhatsApp.";
                return false;
            }

            string digitos = e164.TrimStart('+');
            string url = "https://wa.me/" + digitos + "?text=" + Uri.EscapeDataString(mensaje);

            try
            {
                Clipboard.SetText(mensaje);
            }
            catch
            {
                // El chat igual puede abrirse aunque el portapapeles falle.
            }

            try
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = url,
                    UseShellExecute = true
                });
                return true;
            }
            catch (Exception ex)
            {
                error = "No se pudo abrir WhatsApp. El mensaje quedó copiado para pegarlo manualmente.\n\n" + ex.Message;
                return false;
            }
        }

        private static string SaludoSegunHora()
        {
            int hora = DateTime.Now.Hour;
            if (hora >= 5 && hora < 12)
                return "Buenos días";
            if (hora >= 12 && hora < 19)
                return "Buenas tardes";
            return "Buenas noches";
        }

        private static string ConstruirTituloAviso(bool esMembresia, int dias)
        {
            if (esMembresia)
                return dias < 0 ? "AVISO DE MEMBRESIA VENCIDA" : "AVISO DE MEMBRESIA PENDIENTE";

            return dias < 0 ? "AVISO DE DEUDA VENCIDA" : "AVISO DE DEUDA PENDIENTE";
        }

        private static string ConstruirEstadoVencimiento(int dias)
        {
            if (dias < 0)
            {
                int vencidos = Math.Abs(dias);
                return vencidos == 1 ? "VENCIDA (1 día)" : $"VENCIDA ({vencidos} días)";
            }

            if (dias == 0)
                return "VENCE HOY";

            return dias == 1 ? "1 día restante" : $"{dias} días restantes";
        }

        private static string LeerTexto(DataRow row, string columna)
        {
            if (!row.Table.Columns.Contains(columna) || row[columna] == DBNull.Value || row[columna] == null)
                return string.Empty;

            return row[columna]?.ToString()?.Trim() ?? string.Empty;
        }

        private static decimal LeerDecimal(DataRow row, string columna)
        {
            if (!row.Table.Columns.Contains(columna) || row[columna] == DBNull.Value || row[columna] == null)
                return 0m;

            return Convert.ToDecimal(row[columna]);
        }

        private static int LeerEntero(DataRow row, string columna)
        {
            if (!row.Table.Columns.Contains(columna) || row[columna] == DBNull.Value || row[columna] == null)
                return 0;

            return Convert.ToInt32(row[columna]);
        }

        private static DateTime? LeerFecha(DataRow row, string columna)
        {
            if (!row.Table.Columns.Contains(columna) || row[columna] == DBNull.Value || row[columna] == null)
                return null;

            return Convert.ToDateTime(row[columna]).Date;
        }

        private static bool TieneValor(DataRow row, string columna)
        {
            return row.Table.Columns.Contains(columna)
                && row[columna] != null
                && row[columna] != DBNull.Value;
        }
    }
}
