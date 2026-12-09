using System.ComponentModel;
using System.Data;
using System.Text;
using TallerMecanico.Modelos;
using TallerMecanico.Servicios;
using TallerMecanico.UI;
using static TallerMecanico.UI.Lienzo;

namespace TallerMecanico.Formularios;

/// <summary>
/// Facturas: consulta, impresion (A4 o ticket), registro de pagos y anulacion.
/// No hay alta: las facturas se emiten desde una orden de trabajo o al completar una venta (ver Facturar).
/// Mismo diseno que FrmVentas.
/// </summary>
[DesignerCategory("Code")]
public class FrmFacturas : FrmAbmBase
{
    private const string ColFactura = "Factura / Fecha", ColCliente = "Cliente / RUC", ColOrigen = "Origen",
        ColEstado = "Estado", ColTotal = "Total", ColAcciones = "Acciones";

    private readonly FacturaService _facturas = new();
    private readonly SucursalService _sucursales = new();

    private readonly FiltroFacturas _filtro = new();
    private readonly List<BotonRedondo> _chips = [];
    private readonly BotonRedondo btnFiltros = new() { Text = "Filtros", Icono = Iconos.Filtro };
    private readonly Label lblResumen = new() { AutoSize = true };

    public FrmFacturas()
    {
        Titulo = "Facturas";
        Subtitulo = "Facturas emitidas desde órdenes de trabajo y ventas";
        NombreEntidad = "factura";
        NombreEntidadPlural = "facturas";
        SoloConsulta = true;
        PermiteEliminar = false;

        SuspendLayout();
        ConstruirEncabezado();
        ConstruirHistorial();
        ResumeLayout(true);
    }

    protected override void OnLoad(EventArgs e)
    {
        ElegirPeriodo(2);
        base.OnLoad(e);
    }

    #region Datos

    protected override DataTable ObtenerDatos()
    {
        var tabla = _facturas.Listar(_filtro);
        var vigentes = tabla.Rows.Cast<DataRow>().Where(f => $"{f[ColEstado]}" != EstadoFactura.Anulada.ATexto()).ToList();
        lblResumen.Text = $"Facturado {Gs(vigentes.Sum(f => Convert.ToDecimal(f[ColTotal])))}   ·   " +
                          $"Por cobrar {Gs(vigentes.Sum(f => Convert.ToDecimal(f["saldo"])))}";
        return tabla;
    }

    protected override string DescribirSeleccion() =>
        Convert.ToString(dgvDatos.CurrentRow?.Cells[ColFactura].Value)?.Split('\n')[0] ?? "";

    private Factura FacturaSeleccionada() =>
        _facturas.Obtener(Convert.ToInt64(IdSeleccionado))
        ?? throw new InvalidOperationException("La factura ya no existe. Actualizá la pantalla.");

    #endregion

    #region Encabezado y filtros

    private void ConstruirEncabezado()
    {
        pnlToolbar.Visible = false;
        pnlFooter.Visible = false;
        pnlHeader.Padding = Padding.Empty;
        pnlHeader.Height = Px(122);

        lblTitulo.Font = Fuente(22, true);
        lblTitulo.Location = new Point(Px(22), Px(11));
        lblSubtitulo.Font = Fuente(14);
        lblSubtitulo.ForeColor = Tema.Texto;
        lblSubtitulo.Location = new Point(Px(23), Px(42));
        lblSubtitulo.BringToFront();

        txtBuscar.PlaceholderText = "Buscar por número, cliente o RUC...";
        var cajaBuscar = new CajaTexto(txtBuscar, true);
        var exportar = new BotonRedondo { Text = "Exportar", Icono = Iconos.Exportar };
        var refrescar = new BotonRedondo { Icono = Iconos.Refrescar, TamanoIcono = 15 };
        btnFiltros.Click += (_, _) => MostrarFiltros();
        exportar.Click += (_, _) => Exportar();
        refrescar.Click += (_, _) => { RefrescarGrilla(); Notificar("Datos actualizados."); };
        tipAyuda.SetToolTip(refrescar, "Volver a leer los datos (F5)");
        pnlHeader.Controls.AddRange([cajaBuscar, btnFiltros, exportar, refrescar]);

        var anchos = new[] { 51, 105, 83, 95, 64 };
        var textos = new[] { "Hoy", "Esta semana", "Este mes", "Por cobrar", "Todas" };
        int x = Px(22);
        for (int i = 0; i < textos.Length; i++)
        {
            int indice = i;
            var chip = new BotonRedondo { Text = textos[i], Radio = 16 };
            chip.SetBounds(x, Px(78), Math.Max(Px(anchos[i]), Ancho(textos[i], chip.Font) + Px(24)), Px(32));
            chip.Click += (_, _) => { ElegirPeriodo(indice); RefrescarGrilla(); };
            x = chip.Right + Px(8);
            _chips.Add(chip);
            pnlHeader.Controls.Add(chip);
        }

        void Ubicar()
        {
            int y = Px(24), alto = Px(37), r = pnlHeader.Width - Px(20);
            void Poner(Control c, int ancho, int separacion)
            {
                c.SetBounds(r - ancho, y, ancho, alto);
                r -= ancho + separacion;
            }
            Poner(refrescar, Px(32), Px(8));
            Poner(exportar, Px(94), Px(8));
            Poner(btnFiltros, Px(80), Px(20));
            int ancho = Math.Min(Px(318), r - Math.Max(lblSubtitulo.Right, lblTitulo.Right) - Px(12));
            Poner(cajaBuscar, Math.Max(Px(110), ancho), 0);
        }
        pnlHeader.Resize += (_, _) => Ubicar();
        lblSubtitulo.SizeChanged += (_, _) => Ubicar();
        Ubicar();
    }

    private void ElegirPeriodo(int indice)
    {
        var hoy = DateTime.Today;
        _filtro.Desde = indice switch
        {
            0 => hoy,
            1 => hoy.AddDays(-(((int)hoy.DayOfWeek + 6) % 7)), // lunes
            2 => new DateTime(hoy.Year, hoy.Month, 1),
            _ => null
        };
        _filtro.Estado = indice == 3 ? EstadoFactura.Pendiente : null;
        for (int i = 0; i < _chips.Count; i++)
        {
            _chips[i].Fondo = i == indice ? Color.FromArgb(214, 224, 236) : Color.FromArgb(244, 247, 251);
            _chips[i].Invalidate();
        }
    }

    private void MostrarFiltros()
    {
        var menu = new ContextMenuStrip { Font = Fuente(13) };
        void Opcion(ToolStripMenuItem padre, string texto, bool marcado, Action aplicar)
        {
            var item = new ToolStripMenuItem(texto) { Checked = marcado };
            item.Click += (_, _) =>
            {
                aplicar();
                bool activo = _filtro.Tabla is not null || _filtro.IdSucursal is not null;
                btnFiltros.ColorBorde = activo ? Azul : Lienzo.Borde;
                btnFiltros.ForeColor = activo ? Azul : Tema.Texto;
                RefrescarGrilla();
            };
            padre.DropDownItems.Add(item);
        }

        try
        {
            var estados = new ToolStripMenuItem("Estado");
            Opcion(estados, "Todos", _filtro.Estado is null, () => _filtro.Estado = null);
            foreach (var estado in Enum.GetValues<EstadoFactura>())
                Opcion(estados, estado.ATexto(), _filtro.Estado == estado, () => _filtro.Estado = estado);

            var origenes = new ToolStripMenuItem("Origen");
            Opcion(origenes, "Todos", _filtro.Tabla is null, () => _filtro.Tabla = null);
            foreach (var tabla in new[] { Facturar.TablaOrdenes, Facturar.TablaVentas })
                Opcion(origenes, Facturar.Para(tabla).NombreOrigen, _filtro.Tabla == tabla, () => _filtro.Tabla = tabla);

            var sucursales = new ToolStripMenuItem("Sucursal");
            Opcion(sucursales, "Todas", _filtro.IdSucursal is null, () => _filtro.IdSucursal = null);
            foreach (DataRow f in _sucursales.ListarTodas().Rows)
            {
                int id = Convert.ToInt32(f["id"]);
                Opcion(sucursales, $"{f["nombre"]}", _filtro.IdSucursal == id, () => _filtro.IdSucursal = id);
            }
            menu.Items.AddRange([estados, origenes, sucursales]);
        }
        catch (Exception ex)
        {
            MostrarError("No se pudieron cargar los filtros.", ex);
            return;
        }
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(btnFiltros, 0, btnFiltros.Height);
    }

    /// <summary>Guarda en CSV (se abre con Excel) las facturas que se ven en la grilla.</summary>
    private void Exportar()
    {
        using var dialogo = new SaveFileDialog
        {
            Filter = "CSV para Excel|*.csv", FileName = $"facturas_{DateTime.Today:yyyy-MM-dd}.csv"
        };
        if (dialogo.ShowDialog(this) != DialogResult.OK) return;

        static string Celda(string texto)
        {
            // Excel ejecutaria como formula un texto que empiece asi.
            if (texto.Length > 0 && "=+-@".Contains(texto[0])) texto = "'" + texto;
            return "\"" + texto.Replace("\"", "\"\"") + "\"";
        }
        try
        {
            var csv = new StringBuilder("Factura;Fecha;Cliente;RUC;Origen;Estado;Total;Saldo\r\n");
            foreach (DataGridViewRow f in dgvDatos.Rows)
            {
                string[] Partes(string columna) => $"{f.Cells[columna].Value}\n".Split('\n');
                var factura = Partes(ColFactura);
                var cliente = Partes(ColCliente);
                var origen = Partes(ColOrigen);
                csv.AppendLine(string.Join(";", new[]
                {
                    factura[0], factura[1], cliente[0], cliente[1], $"{origen[0]} {origen[1]}", $"{f.Cells[ColEstado].Value}",
                    Convert.ToDecimal(f.Cells[ColTotal].Value).ToString("0.##", Cultura),
                    Convert.ToDecimal(f.Cells["saldo"].Value).ToString("0.##", Cultura)
                }.Select(Celda)));
            }
            File.WriteAllText(dialogo.FileName, csv.ToString(), new UTF8Encoding(true));
            Notificar($"Se exportaron {dgvDatos.Rows.Count} facturas.");
        }
        catch (Exception ex)
        {
            MostrarError("No se pudo exportar.", ex);
        }
    }

    #endregion

    #region Historial

    private void ConstruirHistorial()
    {
        pnlGrid.Padding = new Padding(Px(22), 0, Px(22), Px(21));
        var pnlTitulo = new Panel { Dock = DockStyle.Top, Height = Px(53), BackColor = Tema.Fondo };
        var lblHistorial = new Label
        {
            Text = "Facturas emitidas", Font = Fuente(18, true), AutoSize = true, Location = new Point(Px(8), Px(19))
        };
        lblResumen.Font = Fuente(14, true);
        lblResumen.ForeColor = Tema.Texto;
        lblResumen.Location = new Point(lblHistorial.Right + Px(24), Px(23));
        lblHistorial.SizeChanged += (_, _) => lblResumen.Left = lblHistorial.Right + Px(24);
        // El estado de la base solo se muestra cuando es un aviso de exito.
        lblEstado.Dock = DockStyle.Right;
        lblEstado.Width = Px(300);
        lblEstado.TextAlign = ContentAlignment.MiddleRight;
        void Avisos() => lblEstado.Visible = lblEstado.Text.StartsWith('✓');
        lblEstado.TextChanged += (_, _) => Avisos();
        pnlTitulo.Controls.Add(lblHistorial);
        pnlTitulo.Controls.Add(lblResumen);
        pnlTitulo.Controls.Add(lblEstado);
        pnlGrid.Controls.Add(pnlTitulo);
        pnlTitulo.SendToBack(); // se acopla antes que la grilla
        Avisos();

        dgvDatos.ColumnHeadersHeight = Px(27);
        dgvDatos.RowTemplate.Height = Px(56);
        dgvDatos.ScrollBars = ScrollBars.Vertical;
        dgvDatos.AlternatingRowsDefaultCellStyle.BackColor = Tema.Superficie;
        dgvDatos.CellPainting += PintarCelda;
        dgvDatos.CellMouseClick += ClicEnGrilla;
        dgvDatos.CellDoubleClick += (_, e) => { if (e.RowIndex >= 0) Ver(); };
        dgvDatos.CellMouseMove += (_, e) =>
            dgvDatos.Cursor = AccionEn(e.RowIndex, e.ColumnIndex, e.X) >= 0 ? Cursors.Hand : Cursors.Default;
        dgvDatos.CellMouseLeave += (_, _) => dgvDatos.Cursor = Cursors.Default;
        dgvDatos.CellToolTipTextNeeded += (_, e) =>
        {
            if (e.RowIndex < 0 || e.ColumnIndex < 0) return;
            e.ToolTipText = dgvDatos.Columns[e.ColumnIndex].Name == ColAcciones ? "Ver · Imprimir · Más opciones" : "";
        };
        dgvDatos.Resize += (_, _) =>
        {
            if (dgvDatos.Width < 20 || dgvDatos.Height < 20) return;
            using var camino = Redondeado(new RectangleF(0, 0, dgvDatos.Width, dgvDatos.Height), Px(10));
            var anterior = dgvDatos.Region;
            dgvDatos.Region = new Region(camino);
            anterior?.Dispose();
        };
    }

    protected override void AjustarColumnas(DataGridView grilla)
    {
        var pesos = new Dictionary<string, (float Peso, int Minimo)>
        {
            [ColFactura] = (150, 140), [ColCliente] = (165, 120), [ColOrigen] = (120, 100),
            [ColEstado] = (100, 100), [ColTotal] = (118, 108), [ColAcciones] = (101, 95)
        };
        foreach (DataGridViewColumn c in grilla.Columns)
        {
            c.SortMode = DataGridViewColumnSortMode.NotSortable;
            c.Visible = pesos.TryGetValue(c.Name, out var p);
            if (!c.Visible) continue;
            c.FillWeight = p.Peso;
            c.MinimumWidth = Px(p.Minimo);
        }
    }

    private void PintarCelda(object? sender, DataGridViewCellPaintingEventArgs e)
    {
        if (e.ColumnIndex < 0 || e.Graphics is not { } g) return;
        var columna = dgvDatos.Columns[e.ColumnIndex].Name;
        var r = e.CellBounds;
        bool seleccionada = e.RowIndex >= 0 && (e.State & DataGridViewElementStates.Selected) != 0;
        using (var fondo = new SolidBrush(e.RowIndex < 0 || seleccionada ? Tema.SuperficieAlterna : Tema.Superficie))
            g.FillRectangle(fondo, r);
        using (var lapiz = new Pen(Tema.Borde))
            g.DrawLine(lapiz, r.Left, r.Bottom - 1, r.Right, r.Bottom - 1);

        var area = new Rectangle(r.X + Px(12), r.Y, r.Width - Px(16), r.Height);
        if (e.RowIndex < 0)
        {
            bool derecha = columna is ColTotal or ColAcciones;
            if (derecha) area.Width -= Px(8);
            Texto(g, columna, Fuente(13, true), Tema.Texto, area, derecha ? TextFormatFlags.Right : TextFormatFlags.Left);
        }
        else if (columna == ColTotal)
        {
            // Total arriba y, si queda saldo, lo que falta cobrar abajo.
            var saldo = Convert.ToDecimal(dgvDatos.Rows[e.RowIndex].Cells["saldo"].Value);
            var total = Convert.ToDecimal(e.Value);
            area = new Rectangle(r.X, r.Y, r.Width - Px(12), r.Height);
            if (saldo > 0 && saldo < total)
            {
                int mitad = r.Height / 2;
                Texto(g, Gs(total), Fuente(15.5f, true), Tema.Texto,
                    new Rectangle(area.X, r.Y + Px(8), area.Width, mitad - Px(6)), TextFormatFlags.Right);
                Texto(g, "Saldo " + Gs(saldo), Fuente(13), Tema.TextoSuave,
                    new Rectangle(area.X, r.Y + mitad - Px(1), area.Width, mitad - Px(6)), TextFormatFlags.Right);
            }
            else
            {
                Texto(g, Gs(total), Fuente(15.5f, true), Tema.Texto, area, TextFormatFlags.Right);
            }
        }
        else if (columna == ColEstado)
        {
            var texto = $"{e.Value}";
            var color = texto switch
            {
                "Pagada" => Color.FromArgb(146, 230, 173),
                "Anulada" => Color.FromArgb(250, 166, 166),
                _ => Color.FromArgb(254, 226, 130)
            };
            int ancho = Ancho(texto, Fuente(14)) + Px(18), alto = Px(23);
            var pastilla = new Rectangle(area.X, r.Y + (r.Height - alto) / 2, ancho, alto);
            Caja(g, pastilla, alto / 2f, color);
            Texto(g, texto, Fuente(14), Color.FromArgb(31, 41, 55), pastilla, TextFormatFlags.HorizontalCenter);
        }
        else if (columna == ColAcciones)
        {
            string[] iconos = [Iconos.Ver, Iconos.Imprimir, Iconos.Puntos];
            for (int i = 0; i < 3; i++)
                Icono(g, iconos[i], 17, Color.FromArgb(51, 65, 85), AreaAccion(r, i));
        }
        else
        {
            var partes = $"{e.Value}\n".Split('\n');
            bool origen = columna == ColOrigen;
            int mitad = r.Height / 2;
            Texto(g, partes[0], Fuente(15, !origen), Tema.Texto, new Rectangle(area.X, r.Y + Px(8), area.Width, mitad - Px(6)));
            Texto(g, partes[1], Fuente(14), origen ? Tema.TextoSuave : Tema.Texto,
                new Rectangle(area.X, r.Y + mitad - Px(1), area.Width, mitad - Px(6)));
        }
        e.Handled = true;
    }

    /// <summary>Los tres iconos ocupan 29 px cada uno, pegados a la derecha.</summary>
    private static Rectangle AreaAccion(Rectangle celda, int indice) =>
        new(celda.Right - Px(96) + indice * Px(29.5f), celda.Y, Px(29), celda.Height);

    private int AccionEn(int fila, int columna, int x)
    {
        if (fila < 0 || columna < 0 || dgvDatos.Columns[columna].Name != ColAcciones) return -1;
        var celda = new Rectangle(0, 0, dgvDatos.Columns[columna].Width, Px(56));
        for (int i = 0; i < 3; i++)
            if (AreaAccion(celda, i).Contains(x, 1)) return i;
        return -1;
    }

    private void ClicEnGrilla(object? sender, DataGridViewCellMouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left) return;
        int accion = AccionEn(e.RowIndex, e.ColumnIndex, e.X);
        if (accion < 0) return;
        dgvDatos.CurrentCell = dgvDatos.Rows[e.RowIndex].Cells[ColFactura];
        switch (accion)
        {
            case 0: Ver(); break;
            case 1: Imprimir(); break;
            default: MostrarOpciones(dgvDatos.GetCellDisplayRectangle(e.ColumnIndex, e.RowIndex, false)); break;
        }
    }

    #endregion

    #region Acciones

    private void Ver()
    {
        try
        {
            var f = FacturaSeleccionada();
            ComprobanteFactura.Ver(this, f, _facturas.DatosImpresion(f));
        }
        catch (Exception ex)
        {
            MostrarError("No se pudo abrir la factura.", ex);
        }
    }

    private void Imprimir()
    {
        try
        {
            var f = FacturaSeleccionada();
            ComprobanteFactura.Imprimir(this, f, _facturas.DatosImpresion(f));
        }
        catch (Exception ex)
        {
            MostrarError("No se pudo imprimir la factura.", ex);
        }
    }

    private void MostrarOpciones(Rectangle celda)
    {
        var id = Convert.ToInt64(IdSeleccionado);
        var estado = Estados.Desde<EstadoFactura>(Convert.ToString(dgvDatos.CurrentRow!.Cells[ColEstado].Value));
        var numero = Convert.ToString(dgvDatos.CurrentRow.Cells["nro_factura"].Value) ?? "";
        var menu = new ContextMenuStrip { Font = Fuente(13) };
        void Opcion(string texto, bool habilitada, Action accion) =>
            menu.Items.Add(new ToolStripMenuItem(texto, null, (_, _) => accion()) { Enabled = habilitada });

        Opcion("Registrar pago", estado == EstadoFactura.Pendiente, () => RegistrarPago(id));
        Opcion("Ver pagos", true, () => VerPagos(id, numero));
        menu.Items.Add(new ToolStripSeparator());
        Opcion("Anular factura", estado != EstadoFactura.Anulada, () =>
        {
            if (MessageBox.Show(this,
                    $"¿Anular la factura {numero}?\n\nLa orden o la venta queda sin factura y se puede volver a facturar. " +
                    "Los pagos registrados quedan como historial. No se puede deshacer.",
                    "Confirmar anulación", MessageBoxButtons.YesNo, MessageBoxIcon.Warning,
                    MessageBoxDefaultButton.Button2) != DialogResult.Yes) return;
            try
            {
                _facturas.Anular(id);
                RefrescarGrilla(id);
                Notificar($"Factura {numero} anulada.");
            }
            catch (Exception ex)
            {
                MostrarError("No se pudo anular la factura.", ex);
            }
        });
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(dgvDatos, celda.Right - Px(30), celda.Y + Px(40));
    }

    /// <summary>Ventana chica para cargar un pago (total o parcial) de la factura.</summary>
    private void RegistrarPago(long id)
    {
        Factura f;
        try
        {
            f = FacturaSeleccionada();
        }
        catch (Exception ex)
        {
            MostrarError("No se pudo abrir la factura.", ex);
            return;
        }

        using var ventana = new Form
        {
            Text = $"Registrar pago · Factura {f.NroFactura}", StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false,
            BackColor = Tema.Superficie, ClientSize = new Size(Px(380), Px(300)), Font = Tema.Fuente
        };
        int x = Px(20), ancho = Px(340);
        var lblSaldo = new Label
        {
            AutoSize = false, Location = new Point(x, Px(14)), Size = new Size(ancho, Px(44)), Font = Fuente(14, true),
            Text = $"Total {Gs(f.Total)}   ·   Pagado {Gs(f.Pagado)}\nSaldo {Gs(f.Saldo)}"
        };
        Label Etiqueta(string texto, int y) => new()
        {
            Text = texto, AutoSize = true, Location = new Point(x, y), Font = Tema.FuenteEtiqueta, ForeColor = Tema.TextoSuave
        };
        var nudMonto = new NumericUpDown
        {
            Location = new Point(x, Px(88)), Width = ancho, Minimum = 0, Maximum = Math.Max(f.Saldo, 1),
            DecimalPlaces = 0, ThousandsSeparator = true, TextAlign = HorizontalAlignment.Right
        };
        nudMonto.Value = Math.Min(f.Saldo, nudMonto.Maximum);
        var cboMetodo = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(x, Px(146)), Width = ancho };
        cboMetodo.Items.AddRange(FacturaService.MetodosPago);
        cboMetodo.SelectedIndex = 0;
        var txtObservacion = new TextBox { Location = new Point(x, Px(204)), Width = ancho, MaxLength = 250 };
        var btnAceptar = new Button { Text = "Registrar", Size = new Size(Px(120), Px(34)), Location = new Point(x + ancho - Px(120), Px(250)) };
        var btnCancelar = new Button { Text = "Cancelar", DialogResult = DialogResult.Cancel, Size = new Size(Px(100), Px(34)),
            Location = new Point(btnAceptar.Left - Px(110), Px(250)) };
        foreach (var c in new Control[] { nudMonto, cboMetodo, txtObservacion }) Tema.Entrada(c);
        Tema.Boton(btnAceptar, Tema.EstiloBoton.Primario);
        Tema.Boton(btnCancelar, Tema.EstiloBoton.Secundario);

        btnAceptar.Click += (_, _) =>
        {
            try
            {
                var estado = _facturas.RegistrarPago(id, nudMonto.Value, cboMetodo.Text, txtObservacion.Text);
                ventana.DialogResult = DialogResult.OK;
                RefrescarGrilla(id);
                Notificar(estado == EstadoFactura.Pagada
                    ? $"Factura {f.NroFactura} pagada."
                    : $"Pago de {Gs(nudMonto.Value)} registrado en la factura {f.NroFactura}.");
            }
            catch (Exception ex)
            {
                MessageBox.Show(ventana, ex.Message, "No se pudo registrar el pago", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        };

        ventana.Controls.AddRange([lblSaldo, Etiqueta("Monto", Px(66)), nudMonto, Etiqueta("Método de pago", Px(124)), cboMetodo,
            Etiqueta("Observación (opcional)", Px(182)), txtObservacion, btnCancelar, btnAceptar]);
        ventana.AcceptButton = btnAceptar;
        ventana.CancelButton = btnCancelar;
        ventana.ShowDialog(this);
    }

    private void VerPagos(long id, string numero)
    {
        try
        {
            var pagos = _facturas.ListarPagos(id);
            var texto = pagos.Rows.Count == 0
                ? "La factura no tiene pagos registrados."
                : string.Join("\n", pagos.Rows.Cast<DataRow>().Select(p =>
                    $"{Convert.ToDateTime(p["fecha_pago"]):dd/MM/yyyy HH:mm}   {Gs(Convert.ToDecimal(p["monto"]))}   {p["metodo"]}" +
                    ($"{p["observacion"]}".Length > 0 ? $"   ({p["observacion"]})" : "")));
            MessageBox.Show(this, texto, $"Pagos de la factura {numero}", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MostrarError("No se pudieron cargar los pagos.", ex);
        }
    }

    #endregion
}
