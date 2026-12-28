using BLL;
using BLL.Commands;
using CORE;
using System;
using System.Data;
using System.Drawing;
using System.Globalization;
using System.Windows.Forms;
using UI.Helpers;
using UI.Theme;

namespace UI.DISEÑO
{
    [System.ComponentModel.DesignerCategory("Form")]
    public partial class FrmClientes : Form
    {
        private ClienteBLL? _service;
        private ClienteBLL service => _service ??= new ClienteBLL();
        private readonly BindingSource _bsClientes = new();
        private int idSeleccionado = 0;
        private bool _modoEdicion;
        private int _idEdicion;
        private readonly int? _clienteIdPreseleccionado;

        private FrmPresentacion _presentacion;

        /// <summary>Constructor para el diseñador de WinForms.</summary>
        public FrmClientes()
        {
            InitializeComponent();
            ThemeHost.Attach(this);
            _presentacion = null!;
        }

        public FrmClientes(FrmPresentacion presentacion)
        {
            InitializeComponent();
            ThemeHost.Attach(this);
            _presentacion = presentacion;
            if (ThemeHost.IsDesignTime())
                return;

            ModuloNavBar.Wire(panelNav, this, ModuloNavBar.ModuloClientes);
            btnBack.Visible = false;
            dgvClientes.DataSource = _bsClientes;
            ConfigurarGridClientes();
            InicializarFichaSaludUi();

            ucFichaResumen.EditarInformacionClick += (_, _) => IniciarEdicionMiembro();
            ucFichaResumen.EliminarMiembroClick += (_, _) => EliminarMiembroSeleccionado();
            ucFichaResumen.Limpiar();
        }

        public FrmClientes(FrmPresentacion presentacion, int clienteIdPreseleccionado)
            : this(presentacion)
        {
            _clienteIdPreseleccionado = clienteIdPreseleccionado;
        }

        private void FrmClientes_Load(object sender, EventArgs e)
        {
            if (ThemeHost.IsDesignTime() || DesignMode)
                return;

            txtFecha.MaxDate = DateTime.Today;
            txtFecha.MinDate = new DateTime(1920, 1, 1);
            dtpFechaIngreso.Enabled = true;
            dtpFechaIngreso.Value = DateTime.Today;

            InicializarFichaSaludUi();
            LimpiarFormularioAlta();
            CargarClientes();
            LimpiarFormularioEdicion();

            AppEventos.OnClienteCatalogoCambiado -= OnClienteCatalogoCambiado;
            AppEventos.OnClienteCatalogoCambiado += OnClienteCatalogoCambiado;

            btnCrear.Visible = AppConfig.IsDevelopment;
            btnCrear.Click -= btnCrear_Click;
            btnCrear.Click += btnCrear_Click;

            if (_clienteIdPreseleccionado.HasValue)
            {
                tabControlClientes.SelectedTab = tabMiembros;
                SeleccionarClientePorId(_clienteIdPreseleccionado.Value);
            }
        }

        private void OnClienteCatalogoCambiado()
        {
            if (IsDisposed || Disposing)
                return;

            if (InvokeRequired)
            {
                try
                {
                    if (IsHandleCreated)
                        BeginInvoke(new Action(OnClienteCatalogoCambiado));
                }
                catch (ObjectDisposedException) { }
                return;
            }

            CargarClientes(idSeleccionado > 0 ? idSeleccionado : null);
        }

        private void tabControlClientes_SelectedIndexChanged(object? sender, EventArgs e)
        {
            if (tabControlClientes.SelectedTab == tabAgregar)
            {
                if (!_modoEdicion)
                    LimpiarFormularioAlta();
            }
            else if (tabControlClientes.SelectedTab == tabMiembros)
            {
                CargarClientes(idSeleccionado > 0 ? idSeleccionado : null);
            }
        }

        private void ConfigurarGridClientes()
        {
            dgvClientes.BorderStyle = BorderStyle.None;
            dgvClientes.AlternatingRowsDefaultCellStyle.BackColor = Color.FromArgb(248, 250, 252);
            dgvClientes.CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            dgvClientes.GridColor = Color.FromArgb(226, 232, 240);
            dgvClientes.DefaultCellStyle.SelectionBackColor = Color.FromArgb(0, 122, 204);
            dgvClientes.DefaultCellStyle.SelectionForeColor = Color.White;
            dgvClientes.DefaultCellStyle.ForeColor = Color.FromArgb(15, 23, 42);
            dgvClientes.DefaultCellStyle.Padding = new Padding(8, 0, 8, 0);
            dgvClientes.BackgroundColor = Color.White;
            dgvClientes.EnableHeadersVisualStyles = false;
            dgvClientes.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(15, 23, 42);
            dgvClientes.ColumnHeadersDefaultCellStyle.ForeColor = Color.White;
            dgvClientes.ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
            dgvClientes.ColumnHeadersDefaultCellStyle.Padding = new Padding(8, 0, 8, 0);
            dgvClientes.ColumnHeadersHeight = 36;
            dgvClientes.DefaultCellStyle.Font = new Font("Segoe UI", 9F);
            dgvClientes.RowTemplate.Height = 32;
            dgvClientes.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
            dgvClientes.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
            dgvClientes.MultiSelect = false;
            dgvClientes.ReadOnly = true;
            dgvClientes.AllowUserToAddRows = false;
            dgvClientes.AllowUserToDeleteRows = false;
            dgvClientes.RowHeadersVisible = false;

            ThemeApplier.ApplyReadOnlyGridBehavior(dgvClientes);

            dgvClientes.CellFormatting -= dgvClientes_CellFormatting;
            dgvClientes.CellFormatting += dgvClientes_CellFormatting;
        }

        private void ConfigurarColumnasClientes()
        {
            if (dgvClientes.Columns.Contains("Sexo"))
                dgvClientes.Columns["Sexo"].Visible = false;

            if (dgvClientes.Columns.Contains("Cedula"))
            {
                dgvClientes.Columns["Cedula"].HeaderText = "Cédula";
                dgvClientes.Columns["Cedula"].FillWeight = 90;
            }

            if (dgvClientes.Columns.Contains("LugarTrabajo"))
                dgvClientes.Columns["LugarTrabajo"].Visible = false;

            if (dgvClientes.Columns.Contains("DireccionTrabajo"))
                dgvClientes.Columns["DireccionTrabajo"].Visible = false;

            if (dgvClientes.Columns.Contains("Estado"))
            {
                dgvClientes.Columns["Estado"].HeaderText = "Estado";
                dgvClientes.Columns["Estado"].DisplayIndex = Math.Min(2, dgvClientes.Columns.Count - 1);
                dgvClientes.Columns["Estado"].FillWeight = 90;
            }

            if (dgvClientes.Columns.Contains("Nombre"))
                dgvClientes.Columns["Nombre"].FillWeight = 140;
        }

        private void dgvClientes_CellFormatting(object? sender, DataGridViewCellFormattingEventArgs e)
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0)
                return;

            if (dgvClientes.Columns.Count == 0 || e.RowIndex >= dgvClientes.Rows.Count)
                return;

            DataGridViewRow fila = dgvClientes.Rows[e.RowIndex];
            if (fila.IsNewRow || !dgvClientes.Columns.Contains("Estado"))
                return;

            string estado = Convert.ToString(fila.Cells["Estado"].Value)?.Trim().ToUpperInvariant() ?? string.Empty;

            // Colores alineados con dgvEstado.
            if (estado == "VENCIDO")
                fila.DefaultCellStyle.BackColor = Color.LightCoral;
            else if (estado == "ACTIVO Y PROGRAMADO")
                fila.DefaultCellStyle.BackColor = Color.PaleGreen;
            else if (estado == "ACTIVO")
                fila.DefaultCellStyle.BackColor = Color.LightGreen;
            else if (estado == "CONGELADO")
                fila.DefaultCellStyle.BackColor = Color.LightSkyBlue;
            else if (estado is "DESACTIVADO" or "SIN MEMBRESIA")
                fila.DefaultCellStyle.BackColor = Color.LightGray;

            if (!string.Equals(dgvClientes.Columns[e.ColumnIndex].Name, "Estado", StringComparison.OrdinalIgnoreCase))
                return;

            e.Value = estado switch
            {
                "ACTIVO" => "ACTIVO",
                "ACTIVO Y PROGRAMADO" => "ACTIVO Y PROGRAMADO",
                "CONGELADO" => "CONGELADO",
                "DESACTIVADO" => "DESACTIVADO",
                "VENCIDO" => "VENCIDO",
                "SIN MEMBRESIA" => "SOLO CLIENTE",
                _ => string.IsNullOrEmpty(estado) ? "SOLO CLIENTE" : estado
            };
            e.FormattingApplied = true;
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            AppEventos.OnClienteCatalogoCambiado -= OnClienteCatalogoCambiado;
            base.OnFormClosed(e);
        }

        // ===============================
        // TAB AGREGAR — alta / edición
        // ===============================
        private void btnCrear_Click(object? sender, EventArgs e)
        {
            if (!AppConfig.IsDevelopment)
            {
                btnCrear.Visible = false;
                return;
            }

            tabControlClientes.SelectedTab = tabAgregar;
            LimpiarFormularioAlta();

            txtNombre.Text = NombrePruebaAleatorio();
            txtTelefono.Text = "8098392136";
            txtDireccion.Text = "Prueba DEV";
            EstablecerSexoEnCombo("Masculino");

            txtEmergenciaNombre.Text = "Contacto prueba";
            txtEmergenciaParentesco.Text = "Familiar";
            txtEmergenciaTelefono.Text = "8098392136";
            chkNingunaEnfermedad.Checked = true;
            chkObjSalud.Checked = true;
            rbExpNunca.Checked = true;
            rbHorManana.Checked = true;

            btnAgregar.Focus();
        }

        private static string NombrePruebaAleatorio()
        {
            string[] nombres = { "Ana", "Luis", "Carmen", "Jose", "Maria", "Pedro", "Laura", "Carlos" };
            string[] apellidos = { "Perez", "Gomez", "Diaz", "Santos", "Reyes", "Cruz", "Mora", "Vega" };
            int n = Random.Shared.Next(nombres.Length);
            int a = Random.Shared.Next(apellidos.Length);
            int serie = Random.Shared.Next(1000, 10000);
            return $"Prueba {nombres[n]} {apellidos[a]} {serie}";
        }

        private void LimpiarFormularioAlta()
        {
            SalirModoEdicion();

            txtNombre.Clear();
            txtDireccion.Clear();
            txtTelefono.Clear();
            txtCedula.Clear();
            txtId.Clear();
            txtId.ReadOnly = true;
            txtId.Visible = false;

            DateTime fechaNacDefault = DateTime.Today.AddYears(-18);
            if (fechaNacDefault < txtFecha.MinDate)
                fechaNacDefault = txtFecha.MinDate;
            if (fechaNacDefault > txtFecha.MaxDate)
                fechaNacDefault = txtFecha.MaxDate;
            txtFecha.Value = fechaNacDefault;
            dtpFechaIngreso.Value = DateTime.Today;
            ActualizarEdad();
            LimpiarCmbSexo();
            LimpiarFichaSaludUi();
        }

        private void SalirModoEdicion()
        {
            _modoEdicion = false;
            _idEdicion = 0;
            btnAgregar.Text = "AGREGAR";
        }

        private bool ValidarAlta(out string mensaje)
        {
            mensaje = "";
            if (string.IsNullOrWhiteSpace(txtNombre.Text))
            {
                mensaje = "El nombre es obligatorio.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(txtTelefono.Text))
            {
                mensaje = "El teléfono del cliente es obligatorio.";
                return false;
            }

            if (txtFecha.Value.Date > DateTime.Today)
            {
                mensaje = "La fecha de nacimiento no puede ser futura.";
                return false;
            }

            if (cmbsexo.SelectedIndex < 0 || cmbsexo.SelectedItem == null)
            {
                mensaje = "Seleccione el sexo del cliente.";
                return false;
            }

            return true;
        }

        private string? ObtenerCedulaUi()
        {
            string cedula = txtCedula.Text?.Trim() ?? "";
            return string.IsNullOrEmpty(cedula) ? null : cedula;
        }

        private string? ObtenerSexoSeleccionado()
        {
            if (cmbsexo.SelectedItem == null)
                return null;
            string sexo = cmbsexo.SelectedItem.ToString()?.Trim() ?? "";
            return string.IsNullOrEmpty(sexo) ? null : sexo;
        }

        private void LimpiarCmbSexo()
        {
            if (cmbsexo.Items.Count > 0)
                cmbsexo.SelectedIndex = -1;
            cmbsexo.Text = "";
        }

        private void EstablecerSexoEnCombo(string? sexo)
        {
            LimpiarCmbSexo();
            if (string.IsNullOrWhiteSpace(sexo))
                return;

            string valor = sexo.Trim();
            for (int i = 0; i < cmbsexo.Items.Count; i++)
            {
                if (string.Equals(cmbsexo.Items[i]?.ToString(), valor, StringComparison.OrdinalIgnoreCase))
                {
                    cmbsexo.SelectedIndex = i;
                    return;
                }
            }

            cmbsexo.Items.Add(valor);
            cmbsexo.SelectedItem = valor;
        }

        private void btnAgregar_Click(object sender, EventArgs e)
        {
            try
            {
                if (!ValidarAlta(out string validacion))
                {
                    MessageBox.Show(validacion);
                    return;
                }

                var ficha = ConstruirFichaDesdeUi();
                string? sexo = ObtenerSexoSeleccionado();
                string? cedula = ObtenerCedulaUi();

                if (_modoEdicion)
                {
                    var resultEdit = ClienteCommandService.EditarConFicha(
                        _idEdicion,
                        txtNombre.Text.Trim(),
                        txtFecha.Value.Date,
                        txtDireccion.Text.Trim(),
                        txtTelefono.Text.Trim(),
                        sexo,
                        ficha,
                        cedula
                    );

                    if (!resultEdit.Success)
                    {
                        MessageBox.Show(resultEdit.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                        return;
                    }

                    int idGuardado = _idEdicion;
                    MessageBox.Show(resultEdit.Message, "Éxito", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    SalirModoEdicion();
                    LimpiarFormularioAlta();
                    tabControlClientes.SelectedTab = tabMiembros;
                    CargarClientes(idGuardado);
                    return;
                }

                var result = ClienteCommandService.AgregarConFicha(
                    txtNombre.Text.Trim(),
                    txtFecha.Value.Date,
                    txtDireccion.Text.Trim(),
                    txtTelefono.Text.Trim(),
                    sexo,
                    ficha,
                    cedula
                );

                if (!result.Success)
                {
                    MessageBox.Show(result.Message, "Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return;
                }

                MessageBox.Show(result.Message, "Éxito", MessageBoxButtons.OK, MessageBoxIcon.Information);

                int nuevoId = result.Payload is int id ? id : 0;
                LimpiarFormularioAlta();
                tabControlClientes.SelectedTab = tabMiembros;
                CargarClientes(nuevoId > 0 ? nuevoId : null);
            }
            catch (Exception ex)
            {
                MessageBox.Show("Error: " + ex.Message);
            }
        }

        // ===============================
        // TAB MIEMBROS — resumen / acciones
        // ===============================
        private void LimpiarFormularioEdicion()
        {
            idSeleccionado = 0;
            ucFichaResumen.Limpiar();
        }

        private void CargarClientes(int? resaltarId = null)
        {
            if (InvokeRequired)
            {
                BeginInvoke(new Action(() => CargarClientes(resaltarId)));
                return;
            }

            _bsClientes.DataSource = service.ObtenerClientes();
            AplicarFiltroBusqueda();
            ActualizarTotalMiembrosRegistrados();
            ConfigurarColumnasClientes();

            if (resaltarId.HasValue && resaltarId.Value > 0)
            {
                SeleccionarClientePorId(resaltarId.Value);
                return;
            }

            dgvClientes.ClearSelection();
            LimpiarFormularioEdicion();
        }

        private void ActualizarTotalMiembrosRegistrados()
        {
            int total = 0;
            int activos = 0;
            int vencidos = 0;
            int soloCliente = 0;

            DataTable? tabla = null;
            if (_bsClientes.DataSource is DataTable dt)
                tabla = dt;
            else if (_bsClientes.DataSource is DataView dv)
                tabla = dv.Table;

            if (tabla != null)
            {
                total = tabla.Rows.Count;
                if (tabla.Columns.Contains("Estado"))
                {
                    foreach (DataRow row in tabla.Rows)
                    {
                        string estado = Convert.ToString(row["Estado"])?.Trim() ?? string.Empty;
                        if (EstadoBLL.EsEstadoActivoVigente(estado))
                            activos++;
                        else if (string.Equals(estado, "VENCIDO", StringComparison.OrdinalIgnoreCase))
                            vencidos++;
                        else if (string.Equals(estado, "SIN MEMBRESIA", StringComparison.OrdinalIgnoreCase)
                                 || string.IsNullOrEmpty(estado))
                            soloCliente++;
                    }
                }
            }
            else if (_bsClientes.List != null)
            {
                total = _bsClientes.List.Count;
            }

            ucFichaResumen.ActualizarTotalMiembros(total, activos, vencidos, soloCliente);
        }

        private void AplicarFiltroBusqueda()
        {
            var termino = txtBuscar.Text.Trim();
            _bsClientes.Filter = string.IsNullOrEmpty(termino)
                ? null
                : BusquedaGridHelper.ConstruirFiltroClientes(termino);
        }

        private static object? ObtenerValorId(DataGridViewRow fila)
        {
            if (fila.DataGridView?.Columns.Contains("Id") == true)
                return fila.Cells["Id"].Value;

            if (fila.DataGridView?.Columns.Contains("ID") == true)
                return fila.Cells["ID"].Value;

            return null;
        }

        private static bool TryObtenerIdCliente(DataGridViewRow fila, out int clienteId)
        {
            clienteId = 0;
            var valor = ObtenerValorId(fila);

            if (valor == null || valor == DBNull.Value)
                return false;

            return int.TryParse(Convert.ToString(valor, CultureInfo.InvariantCulture), out clienteId);
        }

        private void SeleccionarClientePorId(int clienteId)
        {
            foreach (DataGridViewRow fila in dgvClientes.Rows)
            {
                if (!TryObtenerIdCliente(fila, out int id) || id != clienteId)
                    continue;

                fila.Selected = true;
                if (fila.Cells.Count > 0 && fila.Cells[0].Visible)
                    dgvClientes.CurrentCell = fila.Cells[0];
                // Siempre recargar: tras GUARDAR CAMBIOS el Id puede ser el mismo.
                CargarFichaResumen(fila);
                break;
            }
        }

        private void CargarFichaResumen(DataGridViewRow fila)
        {
            if (!TryObtenerIdCliente(fila, out int id) || id <= 0)
            {
                LimpiarFormularioEdicion();
                return;
            }

            idSeleccionado = id;
            string nombre = fila.Cells["Nombre"].Value?.ToString() ?? "";
            string telefono = fila.Cells["Telefono"].Value?.ToString() ?? "";
            string direccion = fila.Cells["Direccion"].Value?.ToString() ?? "";
            string? sexo = null;
            if (dgvClientes.Columns.Contains("Sexo"))
                sexo = fila.Cells["Sexo"].Value?.ToString();

            string? cedula = dgvClientes.Columns.Contains("Cedula")
                ? fila.Cells["Cedula"].Value?.ToString()
                : null;
            string? lugarTrabajo = dgvClientes.Columns.Contains("LugarTrabajo")
                ? fila.Cells["LugarTrabajo"].Value?.ToString()
                : null;
            string? direccionTrabajo = dgvClientes.Columns.Contains("DireccionTrabajo")
                ? fila.Cells["DireccionTrabajo"].Value?.ToString()
                : null;

            DateTime? fechaNac = null;
            if (fila.Cells["FechaNacimiento"].Value != null
                && fila.Cells["FechaNacimiento"].Value != DBNull.Value)
            {
                fechaNac = Convert.ToDateTime(fila.Cells["FechaNacimiento"].Value).Date;
            }

            DTO.ClienteFichaSaludDTO? ficha = null;
            try
            {
                ficha = service.ObtenerFichaSalud(id);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "No se pudo cargar la ficha de salud: " + ex.Message,
                    "Ficha de salud",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }

            ucFichaResumen.Mostrar(
                id, nombre, telefono, direccion, fechaNac, sexo, ficha,
                cedula, lugarTrabajo, direccionTrabajo);
        }

        private void EliminarMiembroSeleccionado()
        {
            int clienteId = ucFichaResumen.ClienteIdCargado > 0
                ? ucFichaResumen.ClienteIdCargado
                : idSeleccionado;

            if (clienteId <= 0)
            {
                MessageBox.Show(
                    "Debe seleccionar un cliente.",
                    "Aviso",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            string nombre = "este cliente";
            foreach (DataGridViewRow r in dgvClientes.Rows)
            {
                if (TryObtenerIdCliente(r, out int id) && id == clienteId)
                {
                    nombre = r.Cells["Nombre"].Value?.ToString()?.Trim() ?? nombre;
                    break;
                }
            }

            var confirmar = MessageBox.Show(
                $"¿Eliminar a \"{nombre}\" (#{clienteId}) de la aplicación?\n\n" +
                "Se permite si está DESACTIVADO o VENCIDO, o si es SOLO CLIENTE, y no tiene deudas pendientes.\n" +
                "Se borra de la base de datos y no se puede deshacer.",
                "Eliminar de la app",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2);

            if (confirmar != DialogResult.Yes)
                return;

            var result = ClienteCommandService.Eliminar(clienteId);
            if (!result.Success)
            {
                MessageBox.Show(
                    result.Message,
                    "No se pudo eliminar",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            idSeleccionado = 0;
            LimpiarFormularioEdicion();
            CargarClientes();
            MessageBox.Show(
                result.Message,
                "Cliente eliminado",
                MessageBoxButtons.OK,
                MessageBoxIcon.Information);
        }

        private void IniciarEdicionMiembro()
        {
            if (idSeleccionado <= 0)
            {
                MessageBox.Show(
                    "Debe seleccionar un cliente.",
                    "Aviso",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            DataGridViewRow? fila = null;
            foreach (DataGridViewRow r in dgvClientes.Rows)
            {
                if (TryObtenerIdCliente(r, out int id) && id == idSeleccionado)
                {
                    fila = r;
                    break;
                }
            }

            if (fila == null)
            {
                MessageBox.Show(
                    "No se encontró el cliente seleccionado en la lista.",
                    "Aviso",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
                return;
            }

            txtId.Text = idSeleccionado.ToString();
            txtId.ReadOnly = true;
            txtId.Visible = true;
            txtNombre.Text = fila.Cells["Nombre"].Value?.ToString() ?? "";
            txtTelefono.Text = fila.Cells["Telefono"].Value?.ToString() ?? "";
            txtDireccion.Text = fila.Cells["Direccion"].Value?.ToString() ?? "";
            txtCedula.Text = dgvClientes.Columns.Contains("Cedula")
                ? fila.Cells["Cedula"].Value?.ToString() ?? ""
                : "";

            if (fila.Cells["FechaNacimiento"].Value != null
                && fila.Cells["FechaNacimiento"].Value != DBNull.Value)
            {
                DateTime fechaNac = Convert.ToDateTime(fila.Cells["FechaNacimiento"].Value).Date;
                if (fechaNac < txtFecha.MinDate)
                    fechaNac = txtFecha.MinDate;
                if (fechaNac > txtFecha.MaxDate)
                    fechaNac = txtFecha.MaxDate;
                txtFecha.Value = fechaNac;
            }

            ActualizarEdad();

            string? sexo = null;
            if (dgvClientes.Columns.Contains("Sexo"))
                sexo = fila.Cells["Sexo"].Value?.ToString();
            EstablecerSexoEnCombo(sexo);

            DTO.ClienteFichaSaludDTO? ficha = null;
            try
            {
                ficha = service.ObtenerFichaSalud(idSeleccionado);
            }
            catch (Exception ex)
            {
                MessageBox.Show(
                    "No se pudo cargar la ficha de salud: " + ex.Message,
                    "Ficha de salud",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Warning);
            }

            PoblarFichaEnUi(ficha);

            _modoEdicion = true;
            _idEdicion = idSeleccionado;
            btnAgregar.Text = "GUARDAR CAMBIOS";
            tabControlClientes.SelectedTab = tabAgregar;
        }

        private void txtBuscar_TextChanged(object sender, EventArgs e)
        {
            AplicarFiltroBusqueda();
        }

        private void dgvClientes_CellClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0) return;
            CargarFichaResumen(dgvClientes.Rows[e.RowIndex]);
        }

        private void dgvClientes_SelectionChanged(object? sender, EventArgs e)
        {
            if (dgvClientes.CurrentRow == null || dgvClientes.CurrentRow.IsNewRow)
            {
                if (dgvClientes.SelectedRows.Count == 0)
                    LimpiarFormularioEdicion();
                return;
            }

            if (!TryObtenerIdCliente(dgvClientes.CurrentRow, out int id) || id <= 0)
                return;

            if (id == idSeleccionado)
                return;

            CargarFichaResumen(dgvClientes.CurrentRow);
        }

        private void dgvClientes_CellDoubleClick(object sender, DataGridViewCellEventArgs e)
        {
            if (e.RowIndex < 0) return;

            var fila = dgvClientes.Rows[e.RowIndex];
            if (!TryObtenerIdCliente(fila, out int clienteId))
                return;

            string nombre = fila.Cells["Nombre"].Value?.ToString() ?? string.Empty;

            var frmHistorial = new FrmHistorialVentas(this, clienteId, nombre);
            frmHistorial.ShowDialog();
        }

        private void layoutNavClientes_Paint(object sender, PaintEventArgs e)
        {

        }

        private void layoutNavClientes_Paint_1(object sender, PaintEventArgs e)
        {

        }

      
    }
}
