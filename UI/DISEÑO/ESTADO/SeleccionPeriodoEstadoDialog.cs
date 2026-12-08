using System;
using System.Globalization;
using System.Windows.Forms;

namespace UI.DISEÑO
{
    /// <summary>
    /// Diálogo de período/filtro para DESCARGAR PDF en Estado.
    /// Combina listado actual (categorías del CMB) + histórico mensual bajo POR AÑOS.
    /// </summary>
    internal static class SeleccionPeriodoEstadoDialog
    {
        /// <summary>Misma lista que cmbEstaCategoria (FrmEstadoClientes).</summary>
        private static readonly string[] CategoriasCmb =
        {
            "TODOS",
            "CON DEUDA",
            "ACTIVOS",
            "VENCIDOS",
            "DESACTIVADOS",
            "CONGELADOS",
            "PAGOS PAL 15",
            "PAGOS PAL FIN DE MES",
            "PREMIUM",
            "PRO",
            "MENSUALIDAD",
            "3X",
            "2X",
            "GLUTEOS GRANDE",
            "ABDOMEN PLANO"
        };

        internal enum TipoOpcion
        {
            Hoy,
            Categoria,
            PorAnios,
            Anio,
            Mes
        }

        internal sealed class OpcionPeriodo
        {
            public TipoOpcion Tipo { get; init; }
            public bool EsHoy => Tipo == TipoOpcion.Hoy;
            public int Mes { get; init; }
            public int Anio { get; init; }
            public string Categoria { get; init; } = string.Empty;
            public string Etiqueta { get; init; } = string.Empty;

            /// <summary>Solo estas opciones generan PDF al confirmar.</summary>
            public bool EsDescargable =>
                Tipo is TipoOpcion.Hoy or TipoOpcion.Categoria or TipoOpcion.Mes;

            public override string ToString() => Etiqueta;
        }

        /// <param name="categoriaPreseleccionada">Valor actual de cmbEstaCategoria (opcional).</param>
        internal static OpcionPeriodo? Mostrar(IWin32Window? owner, string? categoriaPreseleccionada = null)
        {
            var cultura = CultureInfo.GetCultureInfo("es-DO");
            int anioHoy = DateTime.Today.Year;
            bool aniosExpandidos = false;
            int? anioMesesExpandidos = null;

            using var frm = new Form
            {
                Text = "Período del reporte PDF",
                FormBorderStyle = FormBorderStyle.FixedDialog,
                StartPosition = FormStartPosition.CenterParent,
                MaximizeBox = false,
                MinimizeBox = false,
                ClientSize = new System.Drawing.Size(420, 150),
                ShowInTaskbar = false
            };

            var lbl = new Label
            {
                Text = "Seleccione filtro o período:",
                Location = new System.Drawing.Point(16, 16),
                AutoSize = true,
                Font = new System.Drawing.Font("Segoe UI", 10F, System.Drawing.FontStyle.Bold)
            };

            var cmb = new ComboBox
            {
                DropDownStyle = ComboBoxStyle.DropDownList,
                Location = new System.Drawing.Point(16, 48),
                Size = new System.Drawing.Size(388, 28),
                Font = new System.Drawing.Font("Segoe UI", 10F),
                IntegralHeight = false,
                MaxDropDownItems = 16
            };

            var btnOk = new Button
            {
                Text = "Descargar PDF",
                DialogResult = DialogResult.None,
                Location = new System.Drawing.Point(212, 98),
                Size = new System.Drawing.Size(192, 36),
                Font = new System.Drawing.Font("Segoe UI", 9.75F, System.Drawing.FontStyle.Bold)
            };

            var btnCancel = new Button
            {
                Text = "Cancelar",
                DialogResult = DialogResult.Cancel,
                Location = new System.Drawing.Point(16, 98),
                Size = new System.Drawing.Size(120, 36)
            };

            void ReconstruirItems(OpcionPeriodo? preferida)
            {
                cmb.BeginUpdate();
                try
                {
                    cmb.Items.Clear();

                    cmb.Items.Add(new OpcionPeriodo
                    {
                        Tipo = TipoOpcion.Hoy,
                        Anio = anioHoy,
                        Etiqueta = "HOY (todos los miembros del listado)"
                    });

                    foreach (string cat in CategoriasCmb)
                    {
                        cmb.Items.Add(new OpcionPeriodo
                        {
                            Tipo = TipoOpcion.Categoria,
                            Categoria = cat,
                            Anio = anioHoy,
                            Etiqueta = cat
                        });
                    }

                    cmb.Items.Add(new OpcionPeriodo
                    {
                        Tipo = TipoOpcion.PorAnios,
                        Etiqueta = aniosExpandidos ? "▼  POR AÑOS" : "▶  POR AÑOS"
                    });

                    if (aniosExpandidos)
                    {
                        // Años recientes + actual (mismo alcance histórico que el reporte mensual).
                        for (int anio = anioHoy; anio >= anioHoy - 4; anio--)
                        {
                            bool esteAnioAbierto = anioMesesExpandidos == anio;
                            cmb.Items.Add(new OpcionPeriodo
                            {
                                Tipo = TipoOpcion.Anio,
                                Anio = anio,
                                Etiqueta = esteAnioAbierto ? $"    ▼  {anio}" : $"    ▶  {anio}"
                            });

                            if (!esteAnioAbierto)
                                continue;

                            for (int mes = 1; mes <= 12; mes++)
                            {
                                string nombre = cultura.DateTimeFormat.GetMonthName(mes);
                                if (!string.IsNullOrEmpty(nombre))
                                    nombre = char.ToUpper(nombre[0], cultura) + nombre[1..];

                                cmb.Items.Add(new OpcionPeriodo
                                {
                                    Tipo = TipoOpcion.Mes,
                                    Mes = mes,
                                    Anio = anio,
                                    Etiqueta = $"        {nombre} {anio}"
                                });
                            }
                        }
                    }

                    int idx = BuscarIndice(cmb, preferida);
                    cmb.SelectedIndex = idx >= 0 ? idx : 0;
                }
                finally
                {
                    cmb.EndUpdate();
                }
            }

            bool reconstruyendo = false;
            cmb.SelectedIndexChanged += (_, _) =>
            {
                if (reconstruyendo || cmb.SelectedItem is not OpcionPeriodo op)
                    return;

                if (op.Tipo == TipoOpcion.PorAnios)
                {
                    aniosExpandidos = !aniosExpandidos;
                    if (!aniosExpandidos)
                        anioMesesExpandidos = null;

                    reconstruyendo = true;
                    try
                    {
                        ReconstruirItems(new OpcionPeriodo
                        {
                            Tipo = TipoOpcion.PorAnios,
                            Etiqueta = string.Empty
                        });
                    }
                    finally
                    {
                        reconstruyendo = false;
                    }

                    // Reabrir el desplegable para ver años/meses sin un segundo click.
                    cmb.DroppedDown = true;
                    return;
                }

                if (op.Tipo == TipoOpcion.Anio)
                {
                    anioMesesExpandidos = anioMesesExpandidos == op.Anio ? null : op.Anio;
                    aniosExpandidos = true;

                    reconstruyendo = true;
                    try
                    {
                        ReconstruirItems(new OpcionPeriodo
                        {
                            Tipo = TipoOpcion.Anio,
                            Anio = op.Anio,
                            Etiqueta = string.Empty
                        });
                    }
                    finally
                    {
                        reconstruyendo = false;
                    }

                    cmb.DroppedDown = true;
                }
            };

            btnOk.Click += (_, _) =>
            {
                if (cmb.SelectedItem is not OpcionPeriodo op || !op.EsDescargable)
                {
                    MessageBox.Show(
                        frm,
                        aniosExpandidos
                            ? "Seleccione HOY, una categoría o un mes concreto bajo POR AÑOS."
                            : "Seleccione HOY, una categoría, o despliegue POR AÑOS y elija un mes.",
                        "Período del reporte PDF",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return;
                }

                frm.DialogResult = DialogResult.OK;
                frm.Close();
            };

            // Preselección: categoría del CMB del formulario, si coincide.
            OpcionPeriodo? preseleccion = null;
            if (!string.IsNullOrWhiteSpace(categoriaPreseleccionada))
            {
                string cat = categoriaPreseleccionada.Trim();
                if (!string.Equals(cat, "TODOS", StringComparison.OrdinalIgnoreCase))
                {
                    preseleccion = new OpcionPeriodo
                    {
                        Tipo = TipoOpcion.Categoria,
                        Categoria = cat,
                        Etiqueta = cat
                    };
                }
            }

            ReconstruirItems(preseleccion);

            frm.Controls.AddRange(new Control[] { lbl, cmb, btnOk, btnCancel });
            frm.AcceptButton = btnOk;
            frm.CancelButton = btnCancel;

            return frm.ShowDialog(owner) == DialogResult.OK && cmb.SelectedItem is OpcionPeriodo elegida && elegida.EsDescargable
                ? elegida
                : null;
        }

        private static int BuscarIndice(ComboBox cmb, OpcionPeriodo? preferida)
        {
            if (preferida == null)
                return 0;

            for (int i = 0; i < cmb.Items.Count; i++)
            {
                if (cmb.Items[i] is not OpcionPeriodo op)
                    continue;

                if (op.Tipo != preferida.Tipo)
                    continue;

                if (op.Tipo == TipoOpcion.Categoria
                    && string.Equals(op.Categoria, preferida.Categoria, StringComparison.OrdinalIgnoreCase))
                    return i;

                if (op.Tipo == TipoOpcion.Anio && op.Anio == preferida.Anio)
                    return i;

                if (op.Tipo == TipoOpcion.Mes && op.Anio == preferida.Anio && op.Mes == preferida.Mes)
                    return i;

                if (op.Tipo is TipoOpcion.Hoy or TipoOpcion.PorAnios)
                    return i;
            }

            return 0;
        }
    }
}
