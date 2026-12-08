using DTO;
using BLL;
using BLL.Models;
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;
using System.Data;
using CORE;
using UI.Helpers;
using UI.Theme;
using UI;

namespace UI.DISEÑO
{
    [System.ComponentModel.DesignerCategory("Form")]
    public partial class FrmEstadoClientes : Form
    {
        // ===============================
        // INSTANCIAS
        // ===============================
        private readonly EstadoBLL estadoBLL = new EstadoBLL();
        private readonly MembresiaBLL membresiaBLL = new MembresiaBLL();
        private readonly PlanBLL planBLL = new PlanBLL();
        private readonly FrmPresentacion _presentacion;
        private readonly MensajeAutomaticoBLL mensajeBLL = new MensajeAutomaticoBLL();
        private readonly ReporteBLL reporteBLL = new ReporteBLL();
        private readonly ChatBLL chatBLL = new ChatBLL();
        private static readonly CultureInfo CulturaDo = CultureInfo.GetCultureInfo("es-DO");

        // ===============================
        // CONTROL
        // ===============================
        private bool cargando = false;
        /// <summary>Si llega OnPago/etc. durante CargarEstado, no se pierde: se recarga al terminar.</summary>
        private bool _recargaEstadoPendiente;
        private bool _estadoUiInicializado;
        private DateTime _ultimaSyncEstado = DateTime.MinValue;

        /// <summary>Constructor para el diseñador de WinForms.</summary>
        public FrmEstadoClientes()
        {
            InitializeComponent();
            ThemeHost.Attach(this);
            _presentacion = null!;
        }

        public FrmEstadoClientes(FrmPresentacion presentacion)
        {
            InitializeComponent();
            ThemeHost.Attach(this);
            _presentacion = presentacion;
            if (ThemeHost.IsDesignTime())
                return;

            ModuloNavBar.Wire(panelNav, this, ModuloNavBar.ModuloEstado);
        }

        // ===============================
        // OBTENER CLIENTE
        // ===============================
        private int ObtenerClienteSeleccionado()
        {
            if (!TryObtenerClienteDeFila(dgvEstado.CurrentRow, out int id))
                return 0;
            return id;
        }

        private static DataGridViewCell? ObtenerCelda(DataGridViewRow row, string nombreColumna)
        {
            if (row.DataGridView == null)
                return null;

            if (row.DataGridView.Columns.Contains(nombreColumna))
                return row.Cells[nombreColumna];

            foreach (DataGridViewColumn col in row.DataGridView.Columns)
            {
                if (string.Equals(col.Name, nombreColumna, StringComparison.OrdinalIgnoreCase))
                    return row.Cells[col.Index];
            }

            return null;
        }

        private static string ObtenerValorCelda(DataGridViewRow row, string nombreColumna)
        {
            return ObtenerCelda(row, nombreColumna)?.Value?.ToString() ?? "";
        }

        // ===============================
        // LOAD
        // ===============================
        private void FrmEstadoClientes_Load(object? sender, EventArgs e)
        {
            if (_estadoUiInicializado || ThemeHost.IsDesignTime())
                return;

            _estadoUiInicializado = true;

            if (cmbEstaCategoria.SelectedIndex < 0 && cmbEstaCategoria.Items.Count > 0)
                cmbEstaCategoria.SelectedIndex = 0;

            InicializarComboMesesPanel();

            AppEventos.OnPagoRegistrado -= OnDatosEstadoCambiaron;
            AppEventos.OnDeudaModificada -= OnDatosEstadoCambiaron;
            AppEventos.OnEstadoMembresiaCambiada -= OnDatosEstadoCambiaron;
            AppEventos.OnProgramacionActivada -= OnProgramacionActivadaEstado;
            AppEventos.OnPagoRegistrado += OnDatosEstadoCambiaron;
            AppEventos.OnDeudaModificada += OnDatosEstadoCambiaron;
            AppEventos.OnEstadoMembresiaCambiada += OnDatosEstadoCambiaron;
            AppEventos.OnProgramacionActivada += OnProgramacionActivadaEstado;

            ActualizarTextoBotonCalendario();
            AplicarRestriccionTarjetasAzulesCaja();
            CargarEstado();
            timerActualizacion.Start();
        }

        /// <summary>
        /// caja1/caja2/caja3: oculta KPIs monetarios azules (abajo + panel derecho).
        /// No toca cálculos ni el resto de la UI (botones, grid, estados negros).
        /// </summary>
        private void AplicarRestriccionTarjetasAzulesCaja()
        {
            string usuario = (Sesion.Usuario ?? string.Empty).Trim();
            if (usuario.Length == 0)
                return;

            bool esCajaRestringida =
                usuario.Equals("caja1", StringComparison.OrdinalIgnoreCase) ||
                usuario.Equals("caja2", StringComparison.OrdinalIgnoreCase) ||
                usuario.Equals("caja3", StringComparison.OrdinalIgnoreCase);

            if (!esCajaRestringida)
                return;

            // Tarjetas inferiores: MENSUALIDAD, 3x, ABDOMEN PLANO, PREMIUM, PRO
            panel2.Visible = false;
            panel4.Visible = false;
            panel5.Visible = false;
            panel1.Visible = false;
            panel3.Visible = false;

            // Colapsar columnas ocultas; dejar la lista negra de estados a la derecha
            if (tlpKpis.ColumnStyles.Count >= 6)
            {
                tlpKpis.ColumnStyles[0] = new ColumnStyle(SizeType.Percent, 100F);
                tlpKpis.ColumnStyles[1] = new ColumnStyle(SizeType.Absolute, 0F);
                tlpKpis.ColumnStyles[2] = new ColumnStyle(SizeType.Absolute, 0F);
                tlpKpis.ColumnStyles[3] = new ColumnStyle(SizeType.Absolute, 0F);
                tlpKpis.ColumnStyles[4] = new ColumnStyle(SizeType.Absolute, 0F);
                tlpKpis.ColumnStyles[5] = new ColumnStyle(SizeType.Absolute, 320F);
            }

            // Panel derecho: TOTAL / MENSUAL ACTIVOS / QUINCENAL ACTIVOS
            panel7.Visible = false;
            pnlMensualidad.Visible = false;
            pnlQuincena.Visible = false;
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            AppEventos.OnPagoRegistrado -= OnDatosEstadoCambiaron;
            AppEventos.OnDeudaModificada -= OnDatosEstadoCambiaron;
            AppEventos.OnEstadoMembresiaCambiada -= OnDatosEstadoCambiaron;
            AppEventos.OnProgramacionActivada -= OnProgramacionActivadaEstado;
            timerActualizacion.Stop();
            try
            {
                _calendarioPopup?.Close();
                _calendarioPopup?.Dispose();
                _calendarioPopup = null;
            }
            catch
            {
                // ignore
            }
            base.OnFormClosed(e);
        }

        private void OnDatosEstadoCambiaron()
        {
            _ultimaSyncEstado = DateTime.Now;
            CargarEstado();
        }

        private void OnProgramacionActivadaEstado(ProgramacionActivadaEventArgs info)
        {
            _ultimaSyncEstado = DateTime.Now;
            CargarEstado();
        }

        private void ActualizarEtiquetaConteos(DataTable tabla)
        {
            if (lblEstadoConteos == null || lblEstadoConteos.IsDisposed)
                return;

            bool ok = EstadoConteosSSOT.CoincidenConTabla(tabla, out string resumen);
            string sync = _ultimaSyncEstado == DateTime.MinValue
                ? "sin eventos en sesión"
                : $"sync {_ultimaSyncEstado:HH:mm:ss}";

            lblEstadoConteos.Text =
                (ok ? "✓ " : "⚠ ") +
                resumen +
                " · Home usa mismos conteos · WhatsApp solo deudas con saldo · " + sync;
            lblEstadoConteos.ForeColor = ok
                ? Color.FromArgb(64, 64, 64)
                : Color.FromArgb(180, 83, 9);
        }

        private void TimerActualizacion_Tick(object? sender, EventArgs e)
        {
            ActualizarTextoBotonCalendario();
            CargarEstado();
        }

        // ===============================
        // CARGAR DATA
        // ===============================
        private void CargarEstado()
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(CargarEstado));
                return;
            }

            if (IsDisposed || Disposing)
                return;

            // Fuga previa: return silencioso perdía pagos hechos durante el load.
            if (cargando)
            {
                _recargaEstadoPendiente = true;
                return;
            }

            try
            {
                cargando = true;
                _recargaEstadoPendiente = false;
                dgvEstado.SuspendLayout();
                dgvEstado.CellFormatting -= dgvEstado_CellFormatting;

                membresiaBLL.ActualizarVencimientos();

                DataTable tabla = estadoBLL.ObtenerEstadoClientes()
                    ?? throw new InvalidOperationException("No se pudo obtener el estado de clientes.");

                AsegurarColumnasEstado(tabla);
                AsegurarPlanCategoria(tabla);

                bsEstado.DataSource = tabla;
                dgvEstado.DataSource = bsEstado;
                AplicarFiltrosEstado();
                FormatearGrid();
                ActualizarKpisSegunPeriodo(tabla);
                ActualizarKpisCicloVencimiento(tabla);
                ActualizarEtiquetaTiempo();
                ActualizarEtiquetaConteos(tabla);
                ActualizarLabelsConteoCategorias(tabla);
                dgvEstado.ClearSelection();
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error al cargar estado: " + ex.Message);
            }
            finally
            {
                dgvEstado.CellFormatting -= dgvEstado_CellFormatting;
                dgvEstado.CellFormatting += dgvEstado_CellFormatting;
                dgvEstado.ResumeLayout();
                cargando = false;

                if (_recargaEstadoPendiente && !IsDisposed && !Disposing)
                {
                    _recargaEstadoPendiente = false;
                    BeginInvoke(new Action(CargarEstado));
                }
            }
        }

        /// <summary>
        /// Conteos en vivo del DataTable del grid (sin BindingSource.Filter),
        /// mismas reglas que cmbEstaCategoria / EstadoConteosSSOT.
        /// </summary>
        private void ActualizarLabelsConteoCategorias(DataTable? tabla)
        {
            var c = EstadoConteosSSOT.ContarDesdeTabla(tabla);
            int conDeuda = ContarConDeudaDesdeTabla(tabla);

            SetLabelConteoCategoria(lblVencidos, "VENCIDOS", c.Vencidos);
            SetLabelConteoCategoria(lblDesactivados, "DESACTIVADOS", c.Desactivados);
            SetLabelConteoCategoria(lblCongelado, "CONGELADOS", c.Congelados);
            SetLabelConteoCategoria(lblCondeuda, "CON DEUDA", conDeuda);
        }

        /// <summary>Misma regla que filtro CON DEUDA: EstadoDeuda ACTIVA y SaldoPendiente &gt; 0.</summary>
        private static int ContarConDeudaDesdeTabla(DataTable? tabla)
        {
            if (tabla == null
                || !tabla.Columns.Contains("EstadoDeuda")
                || !tabla.Columns.Contains("SaldoPendiente"))
                return 0;

            int n = 0;
            foreach (DataRow row in tabla.Rows)
            {
                string estadoDeuda = Convert.ToString(row["EstadoDeuda"])?.Trim() ?? string.Empty;
                if (!string.Equals(estadoDeuda, "ACTIVA", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (row["SaldoPendiente"] == null || row["SaldoPendiente"] == DBNull.Value)
                    continue;

                if (Convert.ToDecimal(row["SaldoPendiente"]) > 0m)
                    n++;
            }

            return n;
        }

        private static void SetLabelConteoCategoria(Label? label, string titulo, int cantidad)
        {
            if (label == null || label.IsDisposed)
                return;

            // Estilo mockup (viñeta + mayúsculas) con conteo operativo.
            label.Text = "•  " + titulo + ": " + cantidad.ToString("N0", CulturaDo);
        }

        /// <summary>M-A y MENSUALIDAD → bucket MENSUALIDAD; planes especiales con bucket propio; resto → OTROS (solo TOTAL).</summary>
        private static string ClasificarPlanKpi(string nombrePlan) =>
            EstadoBLL.ClasificarPlanParaKpi(nombrePlan);

        private Dictionary<string, decimal> ObtenerPreciosPlanes()
        {
            var map = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
            try
            {
                DataTable planes = planBLL.ObtenerPlanes();
                if (planes == null || !planes.Columns.Contains("Nombre") || !planes.Columns.Contains("Precio"))
                    return map;

                foreach (DataRow row in planes.Rows)
                {
                    string nombre = Convert.ToString(row["Nombre"])?.Trim() ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(nombre))
                        continue;
                    decimal precio = row["Precio"] == DBNull.Value ? 0m : Convert.ToDecimal(row["Precio"]);
                    map[nombre] = precio;
                }
            }
            catch
            {
                // KPI degradado a 0 si no hay catálogo.
            }

            return map;
        }

        private static void SetKpi(Label? label, string text)
        {
            if (label == null || label.IsDisposed)
                return;
            label.Text = text;
        }

        private static void AsegurarColumnasEstado(DataTable tabla)
        {
            string[] requeridas =
            {
                "ID", "Nombre", "Membresia", "FechaInicio", "FechaFin", "Estado",
                "EstadoDeuda", "SaldoPendiente", "MontoFinanciado", "VencimientoDeuda", "MontoPagado"
            };

            foreach (string col in requeridas)
            {
                if (!tabla.Columns.Contains(col))
                    throw new InvalidOperationException(
                        $"La consulta de estado no devolvió la columna '{col}'.");
            }
        }

        // ===============================
        // 🆕 FORMATEAR GRID CON COLUMNAS DE FINANCIAMIENTO
        // ===============================
        private void FormatearGrid()
        {
            if (dgvEstado.Columns.Count == 0)
                return;

            try
            {
                DataGridViewHelper.RunColumnLayout(dgvEstado, () =>
                {
                DataGridViewHelper.HideColumn(dgvEstado, "ID");
                DataGridViewHelper.HideColumn(dgvEstado, "PlanCategoria");

                DataGridViewHelper.ConfigureColumn(dgvEstado, "Nombre", col =>
                {
                    col.HeaderText = "Cliente";
                    DataGridViewHelper.SetColumnFill(col, 200, 150);
                });

                DataGridViewHelper.ConfigureColumn(dgvEstado, "FechaInicio", col =>
                {
                    col.HeaderText = "Inicio";
                    col.DefaultCellStyle.Format = "dd/MM/yyyy";
                    col.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    col.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    DataGridViewHelper.SetColumnFill(col, 90, 100);
                });

                DataGridViewHelper.ConfigureColumn(dgvEstado, "FechaFin", col =>
                {
                    col.HeaderText = "Vencimiento";
                    col.DefaultCellStyle.Format = "dd/MM/yyyy";
                    col.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    col.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;
                    DataGridViewHelper.SetColumnFill(col, 90, 100);
                });

                DataGridViewHelper.ConfigureColumn(dgvEstado, "Membresia", col =>
                {
                    col.HeaderText = "Plan";
                    DataGridViewHelper.SetColumnFill(col, 110, 100);
                });

                DataGridViewHelper.ConfigureColumn(dgvEstado, "MontoPagado", col =>
                {
                    col.HeaderText = "Monto Pagado";
                    col.DefaultCellStyle.Format = "C2";
                    col.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                    DataGridViewHelper.SetColumnFill(col, 100, 100);
                    col.DefaultCellStyle.ForeColor = Color.DarkGreen;
                    col.DefaultCellStyle.Font = new Font(dgvEstado.Font, FontStyle.Bold);
                });

                DataGridViewHelper.ConfigureColumn(dgvEstado, "Estado", col =>
                {
                    col.HeaderText = "Estado";
                    DataGridViewHelper.SetColumnFill(col, 130, 120);
                });

                DataGridViewHelper.ConfigureColumn(dgvEstado, "EstadoDeuda", col =>
                {
                    col.HeaderText = "Estado Deuda";
                    DataGridViewHelper.SetColumnFill(col, 90, 100);
                    col.DefaultCellStyle.Font = new Font(dgvEstado.Font, FontStyle.Bold);
                });

                DataGridViewHelper.ConfigureColumn(dgvEstado, "SaldoPendiente", col =>
                {
                    col.HeaderText = "Saldo Pendiente";
                    col.DefaultCellStyle.Format = "C2";
                    col.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                    DataGridViewHelper.SetColumnFill(col, 100, 100);
                    col.DefaultCellStyle.ForeColor = Color.Red;
                    col.DefaultCellStyle.Font = new Font(dgvEstado.Font, FontStyle.Bold);
                });

                DataGridViewHelper.ConfigureColumn(dgvEstado, "MontoFinanciado", col =>
                {
                    col.HeaderText = "Monto Financiado";
                    col.DefaultCellStyle.Format = "C2";
                    col.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                    DataGridViewHelper.SetColumnFill(col, 110, 100);
                });

                DataGridViewHelper.ConfigureColumn(dgvEstado, "VencimientoDeuda", col =>
                {
                    col.HeaderText = "Vence Deuda";
                    col.DefaultCellStyle.Format = "dd/MM/yyyy";
                    DataGridViewHelper.SetColumnFill(col, 90, 90);
                });
                }, restoreFill: true);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error al formatear grid: {ex.Message}");
            }
        }

        private void AplicarFiltrosEstado()
        {
            if (bsEstado.DataSource == null)
                return;

            var partes = new List<string>();

            string? filtroCategoria = ObtenerFiltroCategoriaEstado();
            if (!string.IsNullOrEmpty(filtroCategoria))
                partes.Add(filtroCategoria);

            var termino = txtBuscar?.Text?.Trim() ?? string.Empty;
            if (!string.IsNullOrEmpty(termino))
                partes.Add("(" + BusquedaGridHelper.ConstruirFiltroEstadoClientes(termino) + ")");

            bsEstado.Filter = partes.Count == 0 ? null : string.Join(" AND ", partes);
        }

        /// <summary>
        /// Filtro UI sobre columnas SSOT ya cargadas. No altera SQL ni conteos home (usan tabla completa).
        /// Activos = ACTIVO + ACTIVO Y PROGRAMADO. Deuda = EstadoDeuda ACTIVA (saldo &gt; 0 en DAL).
        /// PAGOS PAL 15 / FIN DE MES = activos que vencen en la próxima fecha de ciclo.
        /// </summary>
        private string? ObtenerFiltroCategoriaEstado()
        {
            string categoria = cmbEstaCategoria?.SelectedItem?.ToString()?.Trim() ?? "TODOS";
            string activos = "(Estado = 'ACTIVO' OR Estado = 'ACTIVO Y PROGRAMADO')";

            return categoria.ToUpperInvariant() switch
            {
                "CON DEUDA" => "EstadoDeuda = 'ACTIVA' AND SaldoPendiente > 0",
                "ACTIVOS" => activos,
                "VENCIDOS" => "Estado = 'VENCIDO'",
                "DESACTIVADOS" => "Estado = 'DESACTIVADO'",
                "CONGELADOS" => "Estado = 'CONGELADO'",
                "PAGOS PAL 15" => activos + " AND " + ConstruirFiltroFechaFinExacta(MembresiaHelper.ObtenerProximoDia15(DateTime.Today)),
                "PAGOS PAL FIN DE MES" => activos + " AND " + ConstruirFiltroFechaFinExacta(MembresiaHelper.ObtenerProximoFinDeMes(DateTime.Today)),
                "PREMIUM" => "PlanCategoria = 'PREMIUM'",
                "PRO" => "PlanCategoria = 'PRO'",
                "MENSUALIDAD" => "PlanCategoria = 'MENSUALIDAD'",
                "3X" => "PlanCategoria = '3X'",
                "2X" => "PlanCategoria = '2X'",
                "GLUTEOS GRANDE" => "PlanCategoria = 'GLUTEOS GRANDE'",
                "ABDOMEN PLANO" => "PlanCategoria = 'ABDOMEN PLANO'",
                _ => null // TODOS / desconocido → sin filtro de categoría
            };
        }

        /// <summary>
        /// Columna solo para filtrar el grid y el PDF. M-A entra en MENSUALIDAD, igual que los KPIs.
        /// No se muestra en la grilla.
        /// </summary>
        private static void AsegurarPlanCategoria(DataTable tabla)
        {
            if (!tabla.Columns.Contains("Membresia"))
                return;

            if (!tabla.Columns.Contains("PlanCategoria"))
                tabla.Columns.Add("PlanCategoria", typeof(string));

            foreach (DataRow row in tabla.Rows)
            {
                string plan = Convert.ToString(row["Membresia"])?.Trim() ?? string.Empty;
                row["PlanCategoria"] = EstadoBLL.ClasificarPlanParaKpi(plan);
            }
        }

        /// <summary>Filtro DataView para FechaFin en un día calendario (invariant #M/d/yyyy#).</summary>
        private static string ConstruirFiltroFechaFinExacta(DateTime dia)
        {
            DateTime d = dia.Date;
            DateTime siguiente = d.AddDays(1);
            return $"FechaFin >= #{d.Month}/{d.Day}/{d.Year}# AND FechaFin < #{siguiente.Month}/{siguiente.Day}/{siguiente.Year}#";
        }

        private void txtBuscar_TextChanged(object sender, EventArgs e)
        {
            AplicarFiltrosEstado();
        }

        private void cmbEstaCategoria_SelectedIndexChanged(object? sender, EventArgs e)
        {
            if (cargando || !_estadoUiInicializado)
                return;

            AplicarFiltrosEstado();

            if (bsEstado.DataSource is DataTable tabla)
                ActualizarKpisCicloVencimiento(tabla);
        }

        private void dgvEstado_SelectionChanged(object sender, EventArgs e)
        {
            try
            {
                if (dgvEstado.CurrentRow == null)
                {
                    btnRenovar.Enabled = false;
                    btnCongelar.Enabled = false;
                    btnProgramar.Enabled = false;
                    btnWhatsApp.Enabled = false;
                    return;
                }

                int clienteId = ObtenerClienteSeleccionado();
                btnWhatsApp.Enabled = clienteId > 0 && chatBLL.ClienteTieneTelefonoChat(clienteId);

                string estado = ObtenerValorCelda(dgvEstado.CurrentRow, "Estado");
                btnRenovar.Enabled =
                    estado.Equals("VENCIDO", StringComparison.OrdinalIgnoreCase) ||
                    estado.Equals("DESACTIVADO", StringComparison.OrdinalIgnoreCase) ||
                    estado.Equals("SIN MEMBRESIA", StringComparison.OrdinalIgnoreCase);
                btnCongelar.Enabled =
                    EstadoBLL.EsEstadoActivoVigente(estado) ||
                    estado.Equals("CONGELADO", StringComparison.OrdinalIgnoreCase);
                btnProgramar.Enabled =
                    estado.Equals("ACTIVO", StringComparison.OrdinalIgnoreCase);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error en selección del grid: {ex.Message}");
                btnRenovar.Enabled = false;
                btnCongelar.Enabled = false;
                btnProgramar.Enabled = false;
                btnWhatsApp.Enabled = false;
            }
        }

        private void btnWhatsApp_Click(object sender, EventArgs e)
        {
            int clienteId = ObtenerClienteSeleccionado();
            if (clienteId <= 0)
            {
                MessageBox.Show("Seleccione un miembro.", "WhatsApp",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            if (!chatBLL.ClienteTieneTelefonoChat(clienteId))
            {
                MessageBox.Show(
                    "Este miembro no tiene teléfono válido. Actualícelo en Clientes.",
                    "WhatsApp", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            try
            {
                ModuloNavBar.AbrirChat(this, clienteId);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error al abrir chat: " + ex.Message, "WhatsApp",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
            }
        }

        private void dgvEstado_CellDoubleClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0)
                return;

            var fila = dgvEstado.Rows[e.RowIndex];
            string estadoDeuda = ObtenerValorCelda(fila, "EstadoDeuda");

            if (!estadoDeuda.Equals("ACTIVA", StringComparison.OrdinalIgnoreCase)
                && !estadoDeuda.Equals("FINANCIADA", StringComparison.OrdinalIgnoreCase)
                && !estadoDeuda.Equals("CRÉDITO", StringComparison.OrdinalIgnoreCase))
                return;

            if (!TryObtenerClienteDeFila(fila, out int clienteId))
                return;

            AbrirGestionDeudasCliente(clienteId);
        }

        private void dgvEstado_CellMouseDown(object? sender, DataGridViewCellMouseEventArgs e)
        {
            if (e.Button != MouseButtons.Right || e.RowIndex < 0 || dgvEstado.Columns.Count == 0)
                return;

            dgvEstado.ClearSelection();
            dgvEstado.Rows[e.RowIndex].Selected = true;
            int col = e.ColumnIndex >= 0 ? e.ColumnIndex : 0;
            if (col >= dgvEstado.Columns.Count)
                col = 0;
            if (dgvEstado.Rows[e.RowIndex].Cells[col].Visible)
                dgvEstado.CurrentCell = dgvEstado.Rows[e.RowIndex].Cells[col];
            else
            {
                foreach (DataGridViewCell cell in dgvEstado.Rows[e.RowIndex].Cells)
                {
                    if (cell.Visible && cell.OwningColumn.Visible)
                    {
                        dgvEstado.CurrentCell = cell;
                        break;
                    }
                }
            }
        }

        private void mnuAjustarFechaFin_Click(object? sender, EventArgs e)
        {
            try
            {
                if (!TryObtenerClienteDeFila(dgvEstado.CurrentRow, out int clienteId))
                {
                    MessageBox.Show(this, "Selecciona un cliente.", "Aviso",
                        MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }

                string estado = ObtenerValorCelda(dgvEstado.CurrentRow!, "Estado");
                if (!estado.Equals("ACTIVO", StringComparison.OrdinalIgnoreCase)
                    && !estado.Equals("VENCIDO", StringComparison.OrdinalIgnoreCase))
                {
                    MessageBox.Show(this,
                        "Solo se puede ajustar la fecha de vencimiento en miembros ACTIVO o VENCIDO.\n" +
                        "Estado actual: " + estado + ".",
                        "Ajuste de fecha",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return;
                }

                string nombre = ObtenerValorCelda(dgvEstado.CurrentRow!, "Nombre");
                DateTime fechaActual = DateTime.Today;
                var celdaFin = ObtenerCelda(dgvEstado.CurrentRow!, "FechaFin");
                if (celdaFin?.Value != null && celdaFin.Value != DBNull.Value)
                    fechaActual = Convert.ToDateTime(celdaFin.Value).Date;

                using var dlg = new FrmAjustarFechaVencimiento(nombre, fechaActual);
                if (dlg.ShowDialog(this) != DialogResult.OK)
                    return;

                var (anterior, nueva) = membresiaBLL.AjustarFechaFinMembresia(
                    clienteId, dlg.FechaNueva, Sesion.Usuario);

                MessageBox.Show(this,
                    $"Vencimiento actualizado: {anterior:dd/MM/yyyy} → {nueva:dd/MM/yyyy}.",
                    "Éxito",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);

                CargarEstado();
                _presentacion?.CargarDashboard();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this,
                    "No se pudo modificar la fecha: " + ex.Message,
                    "Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private static bool TryObtenerClienteDeFila(DataGridViewRow? fila, out int clienteId)
        {
            clienteId = 0;
            if (fila == null || fila.IsNewRow)
                return false;

            if (fila.DataBoundItem is DataRowView drv)
            {
                if (drv.Row.Table.Columns.Contains("ID")
                    && drv["ID"] != null
                    && drv["ID"] != DBNull.Value
                    && int.TryParse(drv["ID"].ToString(), out clienteId)
                    && clienteId > 0)
                {
                    return true;
                }
            }

            var cell = ObtenerCelda(fila, "ID");
            if (cell?.Value == null || cell.Value == DBNull.Value)
                return false;

            return int.TryParse(cell.Value.ToString(), out clienteId) && clienteId > 0;
        }

        private void AbrirGestionDeudasCliente(int clienteId)
        {
            try
            {
                using var frm = new FrmModuloDeudas(clienteId);
                frm.ShowDialog();
                CargarEstado();
                _presentacion?.CargarDashboard();
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Error al abrir gestión de deudas: " + ex.Message,
                    "Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        // ===============================
        // COLORES
        // ===============================
        /// <summary>
        /// Numeración 1..N de filas visibles (izquierda). Solo pintura de UI;
        /// no altera DataTable, BindingSource, filtros, KPIs ni selección.
        /// </summary>
        private void dgvEstado_RowPostPaint(object? sender, DataGridViewRowPostPaintEventArgs e)
        {
            if (e.RowIndex < 0 || !dgvEstado.RowHeadersVisible)
                return;

            string texto = (e.RowIndex + 1).ToString(CulturaDo);
            var bounds = new Rectangle(
                e.RowBounds.Left + 2,
                e.RowBounds.Top,
                dgvEstado.RowHeadersWidth - 4,
                e.RowBounds.Height);

            Color color = dgvEstado.RowHeadersDefaultCellStyle.ForeColor;
            if (color.IsEmpty)
                color = Color.FromArgb(90, 90, 90);

            TextRenderer.DrawText(
                e.Graphics,
                texto,
                dgvEstado.RowHeadersDefaultCellStyle.Font ?? dgvEstado.Font,
                bounds,
                color,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
        }

        private void dgvEstado_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (cargando || e.RowIndex < 0 || e.ColumnIndex < 0)
                return;

            if (dgvEstado.Columns.Count == 0 || e.RowIndex >= dgvEstado.Rows.Count)
                return;

            DataGridViewRow fila = dgvEstado.Rows[e.RowIndex];
            if (fila.IsNewRow)
                return;

            string estado = ObtenerValorCelda(fila, "Estado").ToUpperInvariant();

            if (estado == "VENCIDO")
                fila.DefaultCellStyle.BackColor = Color.LightCoral;
            else if (estado == "ACTIVO Y PROGRAMADO")
                fila.DefaultCellStyle.BackColor = Color.PaleGreen;
            else if (estado == "ACTIVO")
                fila.DefaultCellStyle.BackColor = Color.LightGreen;
            else if (estado == "CONGELADO")
                fila.DefaultCellStyle.BackColor = Color.LightSkyBlue;
            else if (estado == "DESACTIVADO" || estado == "SIN MEMBRESIA")
                fila.DefaultCellStyle.BackColor = Color.LightGray;

            string colName = dgvEstado.Columns[e.ColumnIndex].Name;

            // Etiquetas legibles en la columna Estado (datos internos: VENCIDO / DESACTIVADO)
            if (string.Equals(colName, "Estado", StringComparison.OrdinalIgnoreCase))
            {
                if (estado == "VENCIDO")
                {
                    e.Value = "CLIENTE VENCIDO";
                    e.FormattingApplied = true;
                }
                else if (estado == "DESACTIVADO")
                {
                    e.Value = "CLIENTE DESACTIVADO";
                    e.FormattingApplied = true;
                }
                else if (estado == "CONGELADO")
                {
                    e.Value = "CLIENTE CONGELADO";
                    e.FormattingApplied = true;
                }
                else if (estado == "ACTIVO Y PROGRAMADO")
                {
                    e.Value = "ACTIVO Y PROGRAMADO";
                    e.FormattingApplied = true;
                }
            }

            // Fechas solo dd/MM/yyyy (evita desalineación por hora/offset)
            if ((string.Equals(colName, "FechaInicio", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(colName, "FechaFin", StringComparison.OrdinalIgnoreCase)
                    || string.Equals(colName, "VencimientoDeuda", StringComparison.OrdinalIgnoreCase))
                && e.Value != null && e.Value != DBNull.Value
                && e.Value is DateTime dt)
            {
                e.Value = dt.ToString("dd/MM/yyyy");
                e.FormattingApplied = true;
                e.CellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
            }

            if (string.Equals(colName, "EstadoDeuda", StringComparison.OrdinalIgnoreCase))
            {
                string estadoDeuda = e.Value?.ToString() ?? string.Empty;
                if (estadoDeuda.Equals("ACTIVA", StringComparison.OrdinalIgnoreCase))
                {
                    decimal montoFin = 0m;
                    var celFin = ObtenerCelda(fila, "MontoFinanciado");
                    if (celFin?.Value != null && celFin.Value != DBNull.Value)
                        decimal.TryParse(celFin.Value.ToString(), out montoFin);

                    e.Value = montoFin > 0m ? "FINANCIADA" : "CRÉDITO";
                    e.FormattingApplied = true;
                    e.CellStyle.BackColor = Color.LightYellow;
                    e.CellStyle.ForeColor = Color.DarkOrange;
                    e.CellStyle.Font = new Font(dgvEstado.Font, FontStyle.Bold);
                }
                else if (estadoDeuda.Equals("N/A", StringComparison.OrdinalIgnoreCase))
                {
                    e.Value = "AL DÍA";
                    e.FormattingApplied = true;
                    e.CellStyle.ForeColor = Color.DarkGreen;
                }
            }

            if (string.Equals(colName, "SaldoPendiente", StringComparison.OrdinalIgnoreCase))
            {
                if (e.Value != null && decimal.TryParse(e.Value.ToString(), out decimal saldo) && saldo > 0)
                {
                    e.CellStyle.BackColor = Color.MistyRose;
                    e.CellStyle.ForeColor = Color.DarkRed;
                    e.CellStyle.Font = new Font(dgvEstado.Font, FontStyle.Bold);
                }
            }
        }

        // ===============================
        // RENOVAR CLIENTE
        // ===============================
        private void btnAñadirMiembro_Click(object sender, EventArgs e)
        {
            try
            {
                using var frm = new UI.DISEÑO.ESTADO.FrmAñadirMiembro();
                frm.ShowDialog(this);
                if (frm.CambioRealizado)
                {
                    CargarEstado();
                    _presentacion?.CargarDashboard();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this,
                    "Error al abrir Añadir miembro: " + ex.Message,
                    "Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private void btnRenovar_Click(object sender, EventArgs e)
        {
            try
            {
                if (!TryObtenerClienteDeFila(dgvEstado.CurrentRow, out int clienteId))
                {
                    MessageBox.Show("Selecciona un cliente.");
                    return;
                }

                string nombre = ObtenerValorCelda(dgvEstado.CurrentRow!, "Nombre");

                RenovacionMembresiaDialog.Mostrar(this, clienteId, nombre, () =>
                {
                    CargarEstado();
                    _presentacion?.CargarDashboard();
                });
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error al renovar: " + ex.Message);
            }
        }

        // ===============================
        // CONGELAR / ACTIVAR
        // ===============================
        private void btnCongelar_Click(object sender, EventArgs e)
        {
            try
            {
                if (!TryObtenerClienteDeFila(dgvEstado.CurrentRow, out int clienteId))
                {
                    MessageBox.Show("Selecciona un cliente.");
                    return;
                }

                string nombreCliente = ObtenerValorCelda(dgvEstado.CurrentRow!, "Nombre");
                using var frm = new FrmCongelarMiembro(clienteId, nombreCliente);
                frm.ShowDialog(this);
                if (frm.CambioRealizado)
                {
                    CargarEstado();
                    _presentacion?.CargarDashboard();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "Error al congelar miembro: " + ex.Message,
                    "Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private void btnProgramar_Click(object sender, EventArgs e)
        {
            try
            {
                var miembros = ObtenerMiembrosActivosDesdeGrid();
                if (miembros.Count == 0)
                {
                    MessageBox.Show(this,
                        "No hay miembros ACTIVOS en el grid para programar.",
                        "Programación",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return;
                }

                TryObtenerClienteDeFila(dgvEstado.CurrentRow, out int seleccionado);

                using var frm = new UI.DISEÑO.ESTADO.FrmProgramacion(miembros, seleccionado);
                frm.ShowDialog(this);
                if (frm.ProgramacionCompletada)
                {
                    CargarEstado();
                    _presentacion?.CargarDashboard();
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show(this,
                    "Error al abrir programación: " + ex.Message,
                    "Programación",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        private List<ProgramacionMiembroItemDTO> ObtenerMiembrosActivosDesdeGrid()
        {
            var lista = new List<ProgramacionMiembroItemDTO>();
            foreach (DataGridViewRow fila in dgvEstado.Rows)
            {
                if (fila.IsNewRow)
                    continue;

                string estado = ObtenerValorCelda(fila, "Estado");
                if (!estado.Equals("ACTIVO", StringComparison.OrdinalIgnoreCase))
                    continue;

                if (!TryObtenerClienteDeFila(fila, out int clienteId))
                    continue;

                DateTime vence = DateTime.Today;
                var celdaFin = ObtenerCelda(fila, "FechaFin");
                if (celdaFin?.Value != null && celdaFin.Value != DBNull.Value)
                    vence = Convert.ToDateTime(celdaFin.Value).Date;

                lista.Add(new ProgramacionMiembroItemDTO
                {
                    ClienteId = clienteId,
                    Nombre = ObtenerValorCelda(fila, "Nombre"),
                    Membresia = ObtenerValorCelda(fila, "Membresia"),
                    FechaVencimiento = vence
                });
            }

            return lista
                .OrderBy(m => m.Nombre, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }

        // ===============================
        // DESACTIVAR CLIENTE
        // ===============================
        private void btnDesactivar_Click(object sender, EventArgs e)
        {
            try
            {
                if (!TryObtenerClienteDeFila(dgvEstado.CurrentRow, out int clienteId))
                {
                    MessageBox.Show("Selecciona un cliente.");
                    return;
                }

                string nombreCliente = ObtenerValorCelda(dgvEstado.CurrentRow!, "Nombre");
                string estadoActual = ObtenerValorCelda(dgvEstado.CurrentRow!, "Estado");
                bool esDesactivado = estadoActual.Equals("DESACTIVADO", StringComparison.OrdinalIgnoreCase);

                DesactivacionMiembroResult resultado =
                    DesactivacionMiembroDialog.Mostrar(this, nombreCliente, esDesactivado);
                if (resultado.Cancelado)
                    return;

                string usuario = Sesion.Usuario ?? "ADMIN";

                if (resultado.Activar)
                {
                    if (!esDesactivado)
                    {
                        MessageBox.Show(
                            "Solo se puede activar un miembro DESACTIVADO.",
                            "Activar",
                            MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                        return;
                    }

                    string motivoActivacion = Microsoft.VisualBasic.Interaction.InputBox(
                        "Motivo de reactivación (opcional):",
                        "Activar miembro",
                        "Reactivación manual");

                    if (motivoActivacion.Length == 0)
                        return;

                    Cursor = Cursors.WaitCursor;
                    try
                    {
                        membresiaBLL.ActivarMiembroDesactivado(clienteId, usuario, motivoActivacion);
                    }
                    finally
                    {
                        Cursor = Cursors.Default;
                    }

                    CargarEstado();
                    _presentacion?.CargarDashboard();
                    MessageBox.Show(
                        "Miembro activado correctamente.",
                        "Activar",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return;
                }

                if (esDesactivado)
                {
                    MessageBox.Show(
                        "El cliente ya está DESACTIVADO.",
                        "Desactivar",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return;
                }

                string motivo = Microsoft.VisualBasic.Interaction.InputBox(
                    "¿Por qué se va el cliente?",
                    "Motivo de salida",
                    "Sin especificar"
                );

                // InputBox: Cancel → ""; Aceptar con default → "Sin especificar".
                if (motivo.Length == 0)
                    return;

                if (string.IsNullOrWhiteSpace(motivo))
                    motivo = "Sin especificar";

                Cursor = Cursors.WaitCursor;
                int resultadoDesactivacion;
                try
                {
                    resultadoDesactivacion = membresiaBLL.DesactivarMiembro(
                        clienteId,
                        usuario,
                        motivo,
                        resultado.ModoDesactivacion);
                }
                finally
                {
                    Cursor = Cursors.Default;
                }

                if (resultadoDesactivacion <= 0)
                {
                    MessageBox.Show(
                        "No se pudo registrar la baja del cliente.",
                        "Error",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }

                // Refrescar primero: el usuario ve el cambio aunque WhatsApp tarde.
                CargarEstado();
                _presentacion?.CargarDashboard();

                MessageBox.Show("Miembro desactivado correctamente.\nEstado: CLIENTE DESACTIVADO.");

                int clienteWhatsApp = clienteId;
                string motivoWhatsApp = motivo;
                System.Threading.Tasks.Task.Run(() =>
                {
                    try
                    {
                        mensajeBLL.EnviarMensajeDesactivacion(clienteWhatsApp, motivoWhatsApp);
                    }
                    catch (Exception ex)
                    {
                        System.Diagnostics.Debug.WriteLine("WhatsApp desactivación: " + ex.Message);
                    }
                });
            }
            catch (Exception ex)
            {
                Cursor = Cursors.Default;
                MessageBox.Show(
                    "Error al desactivar miembro: " + ex.Message,
                    "Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }

        // ===============================
        // PDF ESTADO CLIENTES
        // ===============================
        private void btnDescargarPDF_Click(object? sender, EventArgs e)
        {
            string categoriaForm = cmbEstaCategoria?.SelectedItem?.ToString()?.Trim() ?? "TODOS";
            if (string.IsNullOrWhiteSpace(categoriaForm))
                categoriaForm = "TODOS";

            // Diálogo unificado: categorías del CMB + HOY + POR AÑOS (meses históricos).
            var periodo = SeleccionPeriodoEstadoDialog.Mostrar(this, categoriaForm);
            if (periodo == null)
                return;

            try
            {
                if (periodo.Tipo == SeleccionPeriodoEstadoDialog.TipoOpcion.Categoria)
                {
                    string cat = string.IsNullOrWhiteSpace(periodo.Categoria) ? "TODOS" : periodo.Categoria.Trim();
                    DescargarPdfCategoriaActual(cat);
                    return;
                }

                DataTable detalle;
                DataTable resumen;
                string etiqueta = periodo.Etiqueta.Trim();
                string? nota = null;
                string slug;

                if (periodo.EsHoy)
                {
                    DataTable estado = ObtenerTablaEstadoParaPdf();
                    detalle = ConstruirDetalleCategoria(estado, "TODOS");
                    resumen = estadoBLL.ObtenerResumenDesdeDetalle(detalle);
                    etiqueta = "HOY · TODOS";
                    nota = "Tipo: listado actual de todos los miembros (activos, vencidos, desactivados y congelados).";
                    slug = "Todos";
                }
                else
                {
                    // Mes bajo POR AÑOS → mismo reporte histórico mensual de siempre.
                    detalle = estadoBLL.ObtenerDetalleMembresiasPorMes(periodo.Anio, periodo.Mes);
                    resumen = estadoBLL.ObtenerResumenPlanesPorMes(periodo.Anio, periodo.Mes);
                    slug = $"{periodo.Anio}{periodo.Mes:00}";
                }

                GuardarPdfEstado(detalle, resumen, etiqueta, periodo.EsHoy, nota, slug);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this,
                    "No se pudo generar el PDF: " + ex.Message,
                    "Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                Cursor = Cursors.Default;
            }
        }

        private void DescargarPdfCategoriaActual(string categoria)
        {
            try
            {
                DataTable estado = ObtenerTablaEstadoParaPdf();
                DataTable detalle = ConstruirDetalleCategoria(estado, categoria);
                DataTable resumen = estadoBLL.ObtenerResumenDesdeDetalle(detalle);
                string nota = $"Tipo: listado actual filtrado por {categoria}.";
                string slug = categoria.Replace(' ', '_');
                GuardarPdfEstado(detalle, resumen, categoria, true, nota, slug);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this,
                    "No se pudo generar el PDF: " + ex.Message,
                    "Error",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
                Cursor = Cursors.Default;
            }
        }

        private void GuardarPdfEstado(
            DataTable detalle,
            DataTable resumen,
            string etiqueta,
            bool esListadoActual,
            string? nota,
            string slugArchivo)
        {
            if (detalle.Rows.Count == 0)
            {
                MessageBox.Show(this,
                    "No hay clientes para el filtro seleccionado.",
                    "Reporte PDF",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                return;
            }

            using var sfd = new SaveFileDialog
            {
                Filter = "PDF (*.pdf)|*.pdf",
                DefaultExt = "pdf",
                AddExtension = true,
                FileName = $"EstadoClientes_{slugArchivo}_{DateTime.Now:yyyyMMdd_HHmmss}.pdf"
            };

            if (sfd.ShowDialog(this) != DialogResult.OK)
                return;

            Cursor = Cursors.WaitCursor;
            try
            {
                reporteBLL.GenerarPdfEstadoClientes(
                    resumen,
                    detalle,
                    etiqueta,
                    esListadoActual,
                    DateTime.Now,
                    sfd.FileName,
                    nota);

                DialogResult abrir = MessageBox.Show(this,
                    $"PDF generado correctamente.\n\n{sfd.FileName}\n\n¿Desea abrirlo?",
                    "Reporte PDF",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information);

                if (abrir == DialogResult.Yes)
                {
                    System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo
                    {
                        FileName = sfd.FileName,
                        UseShellExecute = true
                    });
                }
            }
            finally
            {
                Cursor = Cursors.Default;
            }
        }

        private DataTable ObtenerTablaEstadoParaPdf()
        {
            if (bsEstado.DataSource is DataTable tabla && tabla.Columns.Contains("Estado"))
            {
                AsegurarPlanCategoria(tabla);
                return tabla;
            }

            DataTable cargada = estadoBLL.ObtenerEstadoClientes()
                ?? throw new InvalidOperationException("No se pudo obtener el estado de clientes.");
            AsegurarPlanCategoria(cargada);
            return cargada;
        }

        /// <summary>Misma regla que el combo: arma el detalle que el PDF ya sabe imprimir.</summary>
        private static DataTable ConstruirDetalleCategoria(DataTable estado, string categoria)
        {
            var detalle = new DataTable();
            detalle.Columns.Add("Fecha", typeof(DateTime));
            detalle.Columns.Add("Cliente", typeof(string));
            detalle.Columns.Add("Plan", typeof(string));
            detalle.Columns.Add("Movimiento", typeof(string));
            detalle.Columns.Add("Monto", typeof(decimal));

            foreach (DataRow row in estado.Rows)
            {
                if (!FilaCumpleCategoria(row, categoria))
                    continue;

                string cliente = Convert.ToString(row["Nombre"])?.Trim() ?? string.Empty;
                string plan = Convert.ToString(row["Membresia"])?.Trim() ?? string.Empty;
                string movimiento = Convert.ToString(row["Estado"])?.Trim() ?? string.Empty;
                decimal monto = row.Table.Columns.Contains("MontoPagado") && row["MontoPagado"] != DBNull.Value
                    ? Convert.ToDecimal(row["MontoPagado"])
                    : 0m;

                DateTime fecha = DateTime.Today;
                if (row.Table.Columns.Contains("FechaFin") && row["FechaFin"] != null && row["FechaFin"] != DBNull.Value)
                    fecha = Convert.ToDateTime(row["FechaFin"]).Date;
                else if (row.Table.Columns.Contains("FechaInicio") && row["FechaInicio"] != null && row["FechaInicio"] != DBNull.Value)
                    fecha = Convert.ToDateTime(row["FechaInicio"]).Date;

                detalle.Rows.Add(fecha, cliente, plan, movimiento, monto);
            }

            return detalle;
        }

        private static bool FilaCumpleCategoria(DataRow row, string categoria)
        {
            string cat = string.IsNullOrWhiteSpace(categoria) ? "TODOS" : categoria.Trim().ToUpperInvariant();
            if (cat == "TODOS")
                return true;

            string estado = Convert.ToString(row["Estado"])?.Trim() ?? string.Empty;
            bool activo = EstadoBLL.EsEstadoActivoVigente(estado);

            switch (cat)
            {
                case "CON DEUDA":
                    string estadoDeuda = Convert.ToString(row["EstadoDeuda"])?.Trim() ?? string.Empty;
                    decimal saldo = row["SaldoPendiente"] == null || row["SaldoPendiente"] == DBNull.Value
                        ? 0m
                        : Convert.ToDecimal(row["SaldoPendiente"]);
                    return string.Equals(estadoDeuda, "ACTIVA", StringComparison.OrdinalIgnoreCase) && saldo > 0m;
                case "ACTIVOS":
                    return activo;
                case "VENCIDOS":
                    return string.Equals(estado, "VENCIDO", StringComparison.OrdinalIgnoreCase);
                case "DESACTIVADOS":
                    return string.Equals(estado, "DESACTIVADO", StringComparison.OrdinalIgnoreCase);
                case "CONGELADOS":
                    return string.Equals(estado, "CONGELADO", StringComparison.OrdinalIgnoreCase);
                case "PAGOS PAL 15":
                    return activo && FechaFinEs(row, MembresiaHelper.ObtenerProximoDia15(DateTime.Today));
                case "PAGOS PAL FIN DE MES":
                    return activo && FechaFinEs(row, MembresiaHelper.ObtenerProximoFinDeMes(DateTime.Today));
                case "PREMIUM":
                case "PRO":
                case "MENSUALIDAD":
                case "3X":
                case "2X":
                case "GLUTEOS GRANDE":
                case "ABDOMEN PLANO":
                    return string.Equals(Convert.ToString(row["PlanCategoria"])?.Trim(), cat, StringComparison.OrdinalIgnoreCase);
                default:
                    return true;
            }
        }

        private static bool FechaFinEs(DataRow row, DateTime dia)
        {
            if (!row.Table.Columns.Contains("FechaFin") || row["FechaFin"] == null || row["FechaFin"] == DBNull.Value)
                return false;

            return Convert.ToDateTime(row["FechaFin"]).Date == dia.Date;
        }

        // ===============================
        // KPIs POR MES / DÍA (cbmMesesPanel + lblTiempo)
        // ===============================
        private sealed class OpcionMesPanel
        {
            public bool EsHoy { get; init; }
            public bool EsPersonalizado { get; init; }
            public int Mes { get; init; }
            public int Anio { get; init; }
            public DateTime? FechaDia { get; set; }
            public string Etiqueta { get; set; } = string.Empty;

            public override string ToString() => Etiqueta;
        }

        private bool _cmbMesesInicializado;
        private int _cmbMesesIndicePrevio;
        private bool _cmbMesesCambiando;

        private void InicializarComboMesesPanel()
        {
            if (_cmbMesesInicializado || cbmMesesPanel == null || cbmMesesPanel.IsDisposed)
                return;

            cbmMesesPanel.SelectedIndexChanged -= cbmMesesPanel_SelectedIndexChanged;

            int anio = DateTime.Today.Year;
            var items = new object[14];
            items[0] = new OpcionMesPanel { EsHoy = true, Anio = anio, Etiqueta = "HOY" };
            items[1] = new OpcionMesPanel
            {
                EsPersonalizado = true,
                Anio = anio,
                Etiqueta = "PERSONALIZADO…"
            };

            for (int mes = 1; mes <= 12; mes++)
            {
                string nombre = CulturaDo.DateTimeFormat.GetMonthName(mes);
                if (!string.IsNullOrEmpty(nombre))
                    nombre = char.ToUpper(nombre[0], CulturaDo) + nombre[1..];

                items[mes + 1] = new OpcionMesPanel
                {
                    EsHoy = false,
                    Mes = mes,
                    Anio = anio,
                    Etiqueta = $"{nombre} {anio}"
                };
            }

            cbmMesesPanel.Items.Clear();
            cbmMesesPanel.Items.AddRange(items);
            cbmMesesPanel.SelectedIndex = 0;
            _cmbMesesIndicePrevio = 0;
            cbmMesesPanel.SelectedIndexChanged += cbmMesesPanel_SelectedIndexChanged;
            _cmbMesesInicializado = true;
            ActualizarEtiquetaTiempo();
        }

        private void cbmMesesPanel_SelectedIndexChanged(object? sender, EventArgs e)
        {
            if (cargando || !_cmbMesesInicializado || _cmbMesesCambiando)
                return;

            if (cbmMesesPanel.SelectedItem is OpcionMesPanel opcion && opcion.EsPersonalizado)
            {
                DateTime inicial = opcion.FechaDia ?? DateTime.Today;
                DateTime? elegida = SeleccionDiaEstadoDialog.Mostrar(this, inicial);
                if (elegida == null)
                {
                    _cmbMesesCambiando = true;
                    try
                    {
                        if (_cmbMesesIndicePrevio >= 0
                            && _cmbMesesIndicePrevio < cbmMesesPanel.Items.Count)
                            cbmMesesPanel.SelectedIndex = _cmbMesesIndicePrevio;
                    }
                    finally
                    {
                        _cmbMesesCambiando = false;
                    }
                    return;
                }

                opcion.FechaDia = elegida.Value.Date;
                opcion.Etiqueta = elegida.Value.ToString("dd/MM/yyyy", CulturaDo);
                _cmbMesesCambiando = true;
                try
                {
                    // Fuerza refresco del texto del ítem seleccionado.
                    int idx = cbmMesesPanel.SelectedIndex;
                    cbmMesesPanel.Items[idx] = opcion;
                    cbmMesesPanel.SelectedIndex = idx;
                }
                finally
                {
                    _cmbMesesCambiando = false;
                }
            }

            _cmbMesesIndicePrevio = cbmMesesPanel.SelectedIndex;
            ActualizarEtiquetaTiempo();

            if (bsEstado.DataSource is DataTable tablaActual)
                ActualizarKpisSegunPeriodo(tablaActual);
            else
                ActualizarKpisSegunPeriodo(null);
        }

        private void ActualizarEtiquetaTiempo()
        {
            if (lblTiempo == null || lblTiempo.IsDisposed)
                return;

            if (cbmMesesPanel?.SelectedItem is not OpcionMesPanel opcion)
            {
                lblTiempo.Text = "HOY";
                return;
            }

            if (opcion.EsHoy)
            {
                lblTiempo.Text = "HOY";
                return;
            }

            if (opcion.EsPersonalizado && opcion.FechaDia.HasValue)
            {
                lblTiempo.Text = opcion.FechaDia.Value.ToString("dd/MM/yyyy", CulturaDo);
                return;
            }

            lblTiempo.Text = opcion.Etiqueta.ToUpper(CulturaDo);
        }

        private void ActualizarKpisSegunPeriodo(DataTable? tablaEstado)
        {
            if (cbmMesesPanel?.SelectedItem is not OpcionMesPanel opcion || opcion.EsHoy)
            {
                if (tablaEstado != null)
                    ActualizarKpisPlanesActivos(tablaEstado);
                else
                    AplicarKpisAControles(0, 0m, 0, 0m, 0, 0m, 0, 0m, 0, 0m, 0, 0m, 0, 0m);
                return;
            }

            try
            {
                DataTable kpis;
                if (opcion.EsPersonalizado)
                {
                    if (!opcion.FechaDia.HasValue)
                    {
                        AplicarKpisAControles(0, 0m, 0, 0m, 0, 0m, 0, 0m, 0, 0m, 0, 0m, 0, 0m);
                        return;
                    }

                    kpis = estadoBLL.ObtenerKpisPlanesPorDia(opcion.FechaDia.Value);
                }
                else
                {
                    kpis = estadoBLL.ObtenerKpisPlanesPorMes(opcion.Anio, opcion.Mes);
                }

                ActualizarKpisPlanesHistorico(kpis);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"KPI período estado: {ex.Message}");
                AplicarKpisAControles(0, 0m, 0, 0m, 0, 0m, 0, 0m, 0, 0m, 0, 0m, 0, 0m);
            }
        }

        /// <summary>
        /// KPIs de ciclo de vencimiento (regla gimnasio).
        /// Default: activos por tipo de ciclo (día 15 vs fin de mes de su FechaFin).
        /// Con PAGOS PAL 15 / FIN DE MES: proyección del próximo vencimiento de ese ciclo
        /// (quiénes/cuántos/dinero pagarán en esa fecha venidera).
        /// </summary>
        private void ActualizarKpisCicloVencimiento(DataTable? tabla)
        {
            int quincena = 0;
            int finMes = 0;
            decimal montoQuincena = 0m;
            decimal montoFinMes = 0m;

            Dictionary<string, decimal> precios = ObtenerPreciosPlanes();
            bool tieneMontoPagado = tabla != null && tabla.Columns.Contains("MontoPagado");
            bool tieneMembresia = tabla != null && tabla.Columns.Contains("Membresia");

            string categoria = cmbEstaCategoria?.SelectedItem?.ToString()?.Trim().ToUpperInvariant() ?? "TODOS";
            bool soloPagos15 = categoria == "PAGOS PAL 15";
            bool soloPagosFinMes = categoria == "PAGOS PAL FIN DE MES";
            DateTime proximo15 = MembresiaHelper.ObtenerProximoDia15(DateTime.Today);
            DateTime proximoFinMes = MembresiaHelper.ObtenerProximoFinDeMes(DateTime.Today);

            if (tabla != null
                && tabla.Columns.Contains("Estado")
                && tabla.Columns.Contains("FechaFin"))
            {
                foreach (DataRow row in tabla.Rows)
                {
                    string estado = Convert.ToString(row["Estado"])?.Trim() ?? string.Empty;
                    if (!EstadoBLL.EsEstadoActivoVigente(estado))
                        continue;

                    if (row["FechaFin"] == null || row["FechaFin"] == DBNull.Value)
                        continue;

                    DateTime fin = Convert.ToDateTime(row["FechaFin"]).Date;
                    decimal monto = ObtenerMontoActivoCiclo(row, precios, tieneMembresia, tieneMontoPagado);

                    if (soloPagos15)
                    {
                        if (fin == proximo15)
                        {
                            quincena++;
                            montoQuincena += monto;
                        }
                        continue;
                    }

                    if (soloPagosFinMes)
                    {
                        if (fin == proximoFinMes)
                        {
                            finMes++;
                            montoFinMes += monto;
                        }
                        continue;
                    }

                    bool esQuincena = MembresiaHelper.EsCicloDia15(fin);
                    bool esFinMes = MembresiaHelper.EsCicloFinDeMes(fin);
                    if (!esQuincena && !esFinMes)
                        continue;

                    if (esQuincena)
                    {
                        quincena++;
                        montoQuincena += monto;
                    }
                    else
                    {
                        finMes++;
                        montoFinMes += monto;
                    }
                }
            }

            SetKpi(lblCQuincena, quincena.ToString("N0", CulturaDo));
            SetKpi(lblCFinMes, finMes.ToString("N0", CulturaDo));
            SetKpi(lblQuincenalActivo, "RD$ " + montoQuincena.ToString("N2", CulturaDo));
            SetKpi(lblMensualActivo, "RD$ " + montoFinMes.ToString("N2", CulturaDo));
        }

        /// <summary>
        /// Dinero de un activo para KPI de ciclo: precio de catálogo (igual panel planes);
        /// si no hay plan, MontoPagado del grid (columna SSOT EstadoDAL).
        /// </summary>
        private static decimal ObtenerMontoActivoCiclo(
            DataRow row,
            Dictionary<string, decimal> precios,
            bool tieneMembresia,
            bool tieneMontoPagado)
        {
            if (tieneMembresia)
            {
                string plan = Convert.ToString(row["Membresia"])?.Trim() ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(plan)
                    && !string.Equals(plan, "SIN MEMBRESIA", StringComparison.OrdinalIgnoreCase)
                    && precios.TryGetValue(plan, out decimal precioCatalogo)
                    && precioCatalogo > 0m)
                {
                    return precioCatalogo;
                }
            }

            if (tieneMontoPagado
                && row["MontoPagado"] != null
                && row["MontoPagado"] != DBNull.Value)
            {
                return Convert.ToDecimal(row["MontoPagado"]);
            }

            return 0m;
        }

        private void ActualizarKpisPlanesActivos(DataTable tabla)
        {
            int cMensualidad = 0, cPremium = 0, cPro = 0, c3x = 0, cAbdomen = 0, cGluteos = 0, cOtros = 0;
            decimal mMensualidad = 0m, mPremium = 0m, mPro = 0m, m3x = 0m, mAbdomen = 0m, mGluteos = 0m, mOtros = 0m;

            Dictionary<string, decimal> precios = ObtenerPreciosPlanes();

            if (tabla.Columns.Contains("Membresia") && tabla.Columns.Contains("Estado"))
            {
                foreach (DataRow row in tabla.Rows)
                {
                    string estado = Convert.ToString(row["Estado"])?.Trim() ?? string.Empty;
                    if (!EstadoBLL.EsEstadoActivoVigente(estado))
                        continue;

                    string plan = Convert.ToString(row["Membresia"])?.Trim() ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(plan)
                        || string.Equals(plan, "SIN MEMBRESIA", StringComparison.OrdinalIgnoreCase))
                        continue;

                    decimal precio = precios.TryGetValue(plan, out decimal p) ? p : 0m;
                    AcumularKpiPlan(plan, 1, precio,
                        ref cMensualidad, ref mMensualidad,
                        ref cPremium, ref mPremium,
                        ref cPro, ref mPro,
                        ref c3x, ref m3x,
                        ref cAbdomen, ref mAbdomen,
                        ref cGluteos, ref mGluteos,
                        ref cOtros, ref mOtros);
                }
            }

            AplicarKpisAControles(
                cMensualidad, mMensualidad, cPremium, mPremium, cPro, mPro,
                c3x, m3x, cAbdomen, mAbdomen, cGluteos, mGluteos, cOtros, mOtros);
        }

        private void ActualizarKpisPlanesHistorico(DataTable kpis)
        {
            int cMensualidad = 0, cPremium = 0, cPro = 0, c3x = 0, cAbdomen = 0, cGluteos = 0, cOtros = 0;
            decimal mMensualidad = 0m, mPremium = 0m, mPro = 0m, m3x = 0m, mAbdomen = 0m, mGluteos = 0m, mOtros = 0m;

            foreach (DataRow row in kpis.Rows)
            {
                string plan = Convert.ToString(row["PlanNombre"])?.Trim() ?? string.Empty;
                int cantidad = row["Cantidad"] == DBNull.Value ? 0 : Convert.ToInt32(row["Cantidad"]);
                decimal monto = row["MontoTotal"] == DBNull.Value ? 0m : Convert.ToDecimal(row["MontoTotal"]);

                if (cantidad <= 0 && monto <= 0)
                    continue;

                AcumularKpiPlan(plan, cantidad, monto,
                    ref cMensualidad, ref mMensualidad,
                    ref cPremium, ref mPremium,
                    ref cPro, ref mPro,
                    ref c3x, ref m3x,
                    ref cAbdomen, ref mAbdomen,
                    ref cGluteos, ref mGluteos,
                    ref cOtros, ref mOtros);
            }

            AplicarKpisAControles(
                cMensualidad, mMensualidad, cPremium, mPremium, cPro, mPro,
                c3x, m3x, cAbdomen, mAbdomen, cGluteos, mGluteos, cOtros, mOtros);
        }

        private void AcumularKpiPlan(
            string plan, int cantidad, decimal monto,
            ref int cMensualidad, ref decimal mMensualidad,
            ref int cPremium, ref decimal mPremium,
            ref int cPro, ref decimal mPro,
            ref int c3x, ref decimal m3x,
            ref int cAbdomen, ref decimal mAbdomen,
            ref int cGluteos, ref decimal mGluteos,
            ref int cOtros, ref decimal mOtros)
        {
            switch (ClasificarPlanKpi(plan))
            {
                case "MENSUALIDAD":
                    cMensualidad += cantidad;
                    mMensualidad += monto;
                    break;
                case "PREMIUM":
                    cPremium += cantidad;
                    mPremium += monto;
                    break;
                case "PRO":
                    cPro += cantidad;
                    mPro += monto;
                    break;
                case "3X":
                    c3x += cantidad;
                    m3x += monto;
                    break;
                case "2X":
                    // Sin panel KPI dedicado: entra en el total (misma vía que OTROS).
                    cOtros += cantidad;
                    mOtros += monto;
                    break;
                case "ABDOMEN PLANO":
                    cAbdomen += cantidad;
                    mAbdomen += monto;
                    break;
                case "GLUTEOS GRANDE":
                    cGluteos += cantidad;
                    mGluteos += monto;
                    break;
                case "OTROS":
                    cOtros += cantidad;
                    mOtros += monto;
                    break;
            }
        }

        private void AplicarKpisAControles(
            int cMensualidad, decimal mMensualidad,
            int cPremium, decimal mPremium,
            int cPro, decimal mPro,
            int c3x, decimal m3x,
            int cAbdomen, decimal mAbdomen,
            int cGluteos, decimal mGluteos,
            int cOtros, decimal mOtros)
        {
            SetKpi(lblCMensualidad, cMensualidad.ToString("N0", CulturaDo));
            SetKpi(lblMMensualidad, "RD$ " + mMensualidad.ToString("N2", CulturaDo));
            SetKpi(lblCPremium, cPremium.ToString("N0", CulturaDo));
            SetKpi(lblMPremium, "RD$ " + mPremium.ToString("N2", CulturaDo));
            SetKpi(lblCPro, cPro.ToString("N0", CulturaDo));
            SetKpi(lblMPro, "RD$ " + mPro.ToString("N2", CulturaDo));
            SetKpi(lblC3x, c3x.ToString("N0", CulturaDo));
            SetKpi(lblM3x, "RD$ " + m3x.ToString("N2", CulturaDo));
            SetKpi(lblCAbdomenPlano, cAbdomen.ToString("N0", CulturaDo));
            SetKpi(lblMAbdomenPlano, "RD$ " + mAbdomen.ToString("N2", CulturaDo));
            SetKpi(lblCGluteosGrande, cGluteos.ToString("N0", CulturaDo));
            SetKpi(lblMGluteosGrande, "RD$ " + mGluteos.ToString("N2", CulturaDo));

            int cTotal = cMensualidad + cPremium + cPro + c3x + cAbdomen + cGluteos + cOtros;
            decimal mTotal = mMensualidad + mPremium + mPro + m3x + mAbdomen + mGluteos + mOtros;
            SetKpi(lblCTotal, cTotal.ToString("N0", CulturaDo));
            SetKpi(lblMTotal, "RD$ " + mTotal.ToString("N2", CulturaDo));
        }

        // ===============================
        // CERRAR
        // ===============================
        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            timerActualizacion.Stop();
            base.OnFormClosing(e);
        }
    }
}