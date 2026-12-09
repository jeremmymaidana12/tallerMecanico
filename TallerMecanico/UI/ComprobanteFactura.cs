using System.Drawing.Printing;
using TallerMecanico.Modelos;
using TallerMecanico.Servicios;

namespace TallerMecanico.UI;

/// <summary>Formatos de impresion de la factura.</summary>
public enum FormatoFactura
{
    /// <summary>Hoja A4 (impresora comun).</summary>
    A4,
    /// <summary>Ticket de 80 mm (impresora termica).</summary>
    Ticket
}

/// <summary>Ver e imprimir una factura. Al imprimir, el usuario elige A4 o ticket y la impresora.</summary>
public static class ComprobanteFactura
{
    // Se recuerda la ultima eleccion mientras la aplicacion esta abierta.
    private static FormatoFactura _ultimoFormato = FormatoFactura.A4;
    private static readonly Dictionary<FormatoFactura, string> UltimaImpresora = [];

    #region Ver en pantalla

    /// <summary>Muestra la factura vigente de una orden o venta (para "Ver factura" en esas pantallas).</summary>
    public static void VerDe(IWin32Window dueno, string tabla, long idTabla)
    {
        var servicio = new FacturaService();
        var factura = servicio.ObtenerVigente(tabla, idTabla)
                      ?? throw new InvalidOperationException("No tiene una factura vigente. Actualizá la pantalla.");
        Ver(dueno, factura, servicio.DatosImpresion(factura));
    }

    public static void Ver(IWin32Window dueno, Factura f, DatosImpresionFactura d)
    {
        using var ventana = new Form
        {
            Text = $"Factura {f.NroFactura}", StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, BackColor = Tema.Superficie,
            ClientSize = new Size(Lienzo.Px(700), Lienzo.Px(500)), Padding = new Padding(Lienzo.Px(18))
        };
        var grilla = new DataGridView { Dock = DockStyle.Fill };
        Tema.Grilla(grilla);
        foreach (var titulo in new[] { "Cant.", "Descripción", "Precio", "Exentas", "Gravadas 10%" })
            grilla.Columns.Add(titulo, titulo);
        grilla.Columns[1].FillWeight = 220;
        foreach (var i in new[] { 0, 2, 3, 4 })
            grilla.Columns[i].DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
        foreach (var x in f.Detalles)
            grilla.Rows.Add(Lienzo.Numero(x.Cantidad), x.Descripcion, Lienzo.Gs(x.Precio),
                x.Exenta == 0 ? "" : Lienzo.Gs(x.Exenta), x.Gravada == 0 ? "" : Lienzo.Gs(x.Gravada));

        var encabezado = new List<string>
        {
            $"{d.Empresa}   ·   RUC {d.Ruc ?? "—"}   ·   Timbrado {d.Timbrado ?? "—"}",
            $"Fecha: {f.FechaEmision:dd/MM/yyyy HH:mm}   ·   Sucursal: {d.Sucursal}   ·   Origen: {d.Origen}",
            $"Cliente: {d.Cliente}   ·   RUC/CI: {d.DocumentoCliente ?? "—"}",
            $"Estado: {f.Estado.ATexto()}"
        };
        ventana.Controls.Add(grilla);
        ventana.Controls.Add(new Label
        {
            Dock = DockStyle.Top, Height = Lienzo.Px(26 + 20 * encabezado.Count), Font = Lienzo.Fuente(13),
            Text = string.Join("\n", encabezado), ForeColor = Tema.Texto
        });
        var exentas = f.Detalles.Sum(x => x.Exenta);
        var gravadas = f.Detalles.Sum(x => x.Gravada);
        var cobro = f.Estado == EstadoFactura.Pendiente ? $"   ·   Pagado {Lienzo.Gs(f.Pagado)}   ·   Saldo {Lienzo.Gs(f.Saldo)}" : "";
        ventana.Controls.Add(new Label
        {
            Dock = DockStyle.Bottom, Height = Lienzo.Px(64), Font = Lienzo.Fuente(14, true), ForeColor = Tema.Texto,
            TextAlign = ContentAlignment.MiddleRight,
            Text = $"Exentas {Lienzo.Gs(exentas)}   Gravadas 10% {Lienzo.Gs(gravadas)}   IVA 10% {Lienzo.Gs(f.Iva)}{cobro}\n" +
                   $"Total {Lienzo.Gs(f.Total)}"
        });
        ventana.ShowDialog(dueno);
    }

    #endregion

    #region Imprimir

    /// <summary>Pregunta el formato (A4 o ticket) y la impresora, y abre la vista previa.</summary>
    public static void Imprimir(IWin32Window dueno, Factura f, DatosImpresionFactura d)
    {
        if (!ElegirFormato(dueno, out var formato, out var impresora)) return;

        using var documento = new PrintDocument { DocumentName = $"Factura {f.NroFactura}" };
        if (impresora is not null) documento.PrinterSettings.PrinterName = impresora;
        if (formato == FormatoFactura.Ticket)
        {
            // 80 mm = 3,15 pulgadas (las medidas van en centesimas de pulgada). El alto alcanza para el detalle.
            documento.DefaultPageSettings.PaperSize = new PaperSize("Ticket 80 mm", 315, 420 + f.Detalles.Count * 45);
            documento.DefaultPageSettings.Margins = new Margins(8, 8, 10, 10);
            DibujarTicket(documento, f, d);
        }
        else
        {
            DibujarA4(documento, f, d);
        }

        using var vista = new PrintPreviewDialog
        {
            Document = documento, Width = Lienzo.Px(820), Height = Lienzo.Px(700), StartPosition = FormStartPosition.CenterParent
        };
        vista.ShowDialog(dueno);
    }

    /// <summary>Ventana chica para elegir formato e impresora. False si se cancela.</summary>
    private static bool ElegirFormato(IWin32Window dueno, out FormatoFactura formato, out string? impresora)
    {
        formato = _ultimoFormato;
        impresora = null;

        using var ventana = new Form
        {
            Text = "Imprimir factura", StartPosition = FormStartPosition.CenterParent, FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false, MinimizeBox = false, ShowInTaskbar = false, BackColor = Tema.Superficie,
            ClientSize = new Size(Lienzo.Px(380), Lienzo.Px(250)), Font = Tema.Fuente
        };
        int x = Lienzo.Px(20), ancho = Lienzo.Px(340);
        var lblFormato = new Label { Text = "Formato", Font = Tema.FuenteEtiqueta, ForeColor = Tema.TextoSuave, AutoSize = true, Location = new Point(x, Lienzo.Px(16)) };
        var rbA4 = new RadioButton { Text = "Hoja A4 (impresora común)", AutoSize = true, Location = new Point(x, Lienzo.Px(40)) };
        var rbTicket = new RadioButton { Text = "Ticket 80 mm (impresora térmica)", AutoSize = true, Location = new Point(x, Lienzo.Px(68)) };
        var lblImpresora = new Label { Text = "Impresora", Font = Tema.FuenteEtiqueta, ForeColor = Tema.TextoSuave, AutoSize = true, Location = new Point(x, Lienzo.Px(106)) };
        var cboImpresora = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, Location = new Point(x, Lienzo.Px(130)), Width = ancho };
        var btnAceptar = new Button { Text = "Vista previa", DialogResult = DialogResult.OK, Size = new Size(Lienzo.Px(130), Lienzo.Px(34)),
            Location = new Point(x + ancho - Lienzo.Px(130), Lienzo.Px(196)) };
        var btnCancelar = new Button { Text = "Cancelar", DialogResult = DialogResult.Cancel, Size = new Size(Lienzo.Px(100), Lienzo.Px(34)),
            Location = new Point(btnAceptar.Left - Lienzo.Px(110), Lienzo.Px(196)) };
        Tema.Boton(btnAceptar, Tema.EstiloBoton.Primario);
        Tema.Boton(btnCancelar, Tema.EstiloBoton.Secundario);
        Tema.Entrada(cboImpresora);

        string porDefecto = "";
        try
        {
            porDefecto = new PrinterSettings().PrinterName;
            foreach (string nombre in PrinterSettings.InstalledPrinters) cboImpresora.Items.Add(nombre);
        }
        catch
        {
            // Sin servicio de impresion: igual se puede ver la vista previa.
        }

        void ElegirImpresora()
        {
            var actual = rbTicket.Checked ? FormatoFactura.Ticket : FormatoFactura.A4;
            var buscada = UltimaImpresora.TryGetValue(actual, out var ultima) ? ultima : porDefecto;
            int indice = cboImpresora.Items.IndexOf(buscada);
            if (indice < 0) indice = cboImpresora.Items.IndexOf(porDefecto);
            if (indice < 0 && cboImpresora.Items.Count > 0) indice = 0;
            cboImpresora.SelectedIndex = indice;
        }
        rbA4.Checked = _ultimoFormato == FormatoFactura.A4;
        rbTicket.Checked = _ultimoFormato == FormatoFactura.Ticket;
        rbA4.CheckedChanged += (_, _) => ElegirImpresora();
        ElegirImpresora();

        ventana.Controls.AddRange([lblFormato, rbA4, rbTicket, lblImpresora, cboImpresora, btnCancelar, btnAceptar]);
        ventana.AcceptButton = btnAceptar;
        ventana.CancelButton = btnCancelar;
        if (ventana.ShowDialog(dueno) != DialogResult.OK) return false;

        formato = rbTicket.Checked ? FormatoFactura.Ticket : FormatoFactura.A4;
        impresora = cboImpresora.SelectedItem as string;
        _ultimoFormato = formato;
        if (impresora is not null) UltimaImpresora[formato] = impresora;
        return true;
    }

    /// <summary>Factura en hoja A4: encabezado en recuadros, detalle con columnas y liquidacion del IVA.</summary>
    private static void DibujarA4(PrintDocument documento, Factura f, DatosImpresionFactura d)
    {
        int siguiente = 0;
        documento.BeginPrint += (_, _) => siguiente = 0;
        documento.PrintPage += (_, e) =>
        {
            var g = e.Graphics!;
            using var normal = new Font("Segoe UI", 9.5f);
            using var negrita = new Font("Segoe UI", 9.5f, FontStyle.Bold);
            using var grande = new Font("Segoe UI", 14, FontStyle.Bold);
            using var derecha = new StringFormat { Alignment = StringAlignment.Far };
            using var centro = new StringFormat { Alignment = StringAlignment.Center };
            var m = e.MarginBounds;
            float izq = m.Left, der = m.Right, y = m.Top, alto = normal.GetHeight(g) * 1.35f;

            // Encabezado: empresa a la izquierda, datos de la factura a la derecha.
            float altoCaja = alto * 5.2f, medio = izq + (der - izq) * 0.6f;
            g.DrawRectangle(Pens.Black, izq, y, medio - izq, altoCaja);
            g.DrawRectangle(Pens.Black, medio, y, der - medio, altoCaja);
            g.DrawString(d.Empresa, grande, Brushes.Black, izq + 8, y + 6);
            float ye = y + 6 + grande.GetHeight(g) * 1.2f;
            foreach (var linea in new[] { d.DireccionEmpresa, $"Sucursal: {d.Sucursal}" + (d.DireccionSucursal is null ? "" : $" - {d.DireccionSucursal}") })
            {
                if (string.IsNullOrWhiteSpace(linea)) continue;
                g.DrawString(linea, normal, Brushes.Black, new RectangleF(izq + 8, ye, medio - izq - 16, alto));
                ye += alto;
            }
            var caja = new RectangleF(medio, y + 6, der - medio, alto);
            foreach (var (texto, fuente) in new[] {
                         ($"RUC {d.Ruc ?? "—"}", negrita), ($"Timbrado N° {d.Timbrado ?? "—"}", normal),
                         ("FACTURA", grande), ($"N° {f.NroFactura}", negrita) })
            {
                g.DrawString(texto, fuente, Brushes.Black, caja, centro);
                caja.Y += fuente.GetHeight(g) * 1.25f;
            }
            y += altoCaja + alto * 0.6f;

            // Cliente
            if (siguiente == 0)
            {
                float altoCliente = alto * 3.4f;
                g.DrawRectangle(Pens.Black, izq, y, der - izq, altoCliente);
                g.DrawString($"Fecha de emisión: {f.FechaEmision:dd/MM/yyyy HH:mm}", normal, Brushes.Black, izq + 8, y + 5);
                g.DrawString($"Origen: {d.Origen}", normal, Brushes.Black, der - 8, y + 5, derecha);
                g.DrawString($"Nombre o razón social: {d.Cliente}", normal, Brushes.Black, izq + 8, y + 5 + alto);
                g.DrawString($"RUC / CI: {d.DocumentoCliente ?? "—"}", normal, Brushes.Black, der - 8, y + 5 + alto, derecha);
                if (!string.IsNullOrWhiteSpace(d.DireccionCliente))
                    g.DrawString($"Dirección: {d.DireccionCliente}", normal, Brushes.Black, izq + 8, y + 5 + alto * 2);
                y += altoCliente + alto * 0.6f;
            }

            // Detalle: Cant. | Descripcion | Precio unit. | Exentas | Gravadas 10%
            float cCant = izq + 50, cDesc = izq + 60, cPrecio = der - 230, cExenta = der - 115, cGravada = der;
            void Fila(Font fuente, string cant, string desc, string precio, string exenta, string gravada)
            {
                g.DrawString(cant, fuente, Brushes.Black, cCant, y, derecha);
                g.DrawString(desc, fuente, Brushes.Black, new RectangleF(cDesc, y, cPrecio - 110 - cDesc, alto));
                g.DrawString(precio, fuente, Brushes.Black, cPrecio, y, derecha);
                g.DrawString(exenta, fuente, Brushes.Black, cExenta, y, derecha);
                g.DrawString(gravada, fuente, Brushes.Black, cGravada, y, derecha);
                y += alto;
            }
            Fila(negrita, "Cant.", "Descripción", "Precio unit.", "Exentas", "Gravadas 10%");
            g.DrawLine(Pens.Black, izq, y, der, y);
            y += alto * 0.2f;
            while (siguiente < f.Detalles.Count)
            {
                if (y > m.Bottom - alto * 7) { e.HasMorePages = true; return; }
                var x = f.Detalles[siguiente++];
                Fila(normal, Lienzo.Numero(x.Cantidad), x.Descripcion, Lienzo.Gs(x.Precio),
                    x.Exenta == 0 ? "" : Lienzo.Gs(x.Exenta), x.Gravada == 0 ? "" : Lienzo.Gs(x.Gravada));
            }

            // Totales y liquidacion del IVA
            g.DrawLine(Pens.Black, izq, y, der, y);
            y += alto * 0.2f;
            Fila(normal, "", "Subtotales", "", Lienzo.Gs(f.Detalles.Sum(x => x.Exenta)), Lienzo.Gs(f.Detalles.Sum(x => x.Gravada)));
            Fila(negrita, "", "TOTAL A PAGAR", "", "", Lienzo.Gs(f.Total));
            Fila(normal, "", $"Liquidación del IVA:  10%  {Lienzo.Gs(f.Iva)}", "", "Total IVA", Lienzo.Gs(f.Iva));
            if (f.Estado == EstadoFactura.Pendiente && f.Pagado > 0)
                Fila(normal, "", $"Pagado {Lienzo.Gs(f.Pagado)}", "", "Saldo", Lienzo.Gs(f.Saldo));
            if (f.Estado == EstadoFactura.Anulada)
            {
                y += alto;
                g.DrawString("ANULADA", grande, Brushes.Black, new RectangleF(izq, y, der - izq, alto * 2), centro);
            }
            e.HasMorePages = false;
        };
    }

    /// <summary>Factura en ticket de 80 mm: todo en una columna, letra chica.</summary>
    private static void DibujarTicket(PrintDocument documento, Factura f, DatosImpresionFactura d)
    {
        documento.PrintPage += (_, e) =>
        {
            var g = e.Graphics!;
            using var normal = new Font("Consolas", 7.5f);
            using var negrita = new Font("Consolas", 7.5f, FontStyle.Bold);
            using var titulo = new Font("Consolas", 9f, FontStyle.Bold);
            using var centro = new StringFormat { Alignment = StringAlignment.Center };
            using var derecha = new StringFormat { Alignment = StringAlignment.Far };
            var m = e.MarginBounds;
            float izq = m.Left, der = m.Right, ancho = m.Width, y = m.Top;

            void Centrado(string? texto, Font fuente)
            {
                if (string.IsNullOrWhiteSpace(texto)) return;
                var tam = g.MeasureString(texto, fuente, (int)ancho, centro);
                g.DrawString(texto, fuente, Brushes.Black, new RectangleF(izq, y, ancho, tam.Height), centro);
                y += tam.Height;
            }
            void Izquierda(string texto, Font fuente)
            {
                var tam = g.MeasureString(texto, fuente, (int)ancho);
                g.DrawString(texto, fuente, Brushes.Black, new RectangleF(izq, y, ancho, tam.Height));
                y += tam.Height;
            }
            void DosColumnas(string a, string b, Font fuente)
            {
                g.DrawString(a, fuente, Brushes.Black, izq, y);
                g.DrawString(b, fuente, Brushes.Black, der, y, derecha);
                y += fuente.GetHeight(g);
            }
            void Separador()
            {
                y += 2;
                using var lapiz = new Pen(Color.Black) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
                g.DrawLine(lapiz, izq, y, der, y);
                y += 4;
            }

            Centrado(d.Empresa, titulo);
            Centrado($"RUC {d.Ruc ?? "—"}", normal);
            Centrado(d.DireccionEmpresa, normal);
            Centrado($"Sucursal: {d.Sucursal}", normal);
            Centrado($"Timbrado N° {d.Timbrado ?? "—"}", normal);
            Separador();
            Centrado($"FACTURA N° {f.NroFactura}", negrita);
            Centrado($"{f.FechaEmision:dd/MM/yyyy HH:mm}   ·   {d.Origen}", normal);
            Separador();
            Izquierda($"Cliente: {d.Cliente}", normal);
            Izquierda($"RUC/CI: {d.DocumentoCliente ?? "—"}", normal);
            Separador();
            foreach (var x in f.Detalles)
            {
                Izquierda(x.Descripcion, normal);
                DosColumnas($"  {Lienzo.Numero(x.Cantidad)} x {Lienzo.Gs(x.Precio)}{(x.Exenta > 0 ? "  (E)" : "")}",
                    Lienzo.Gs(x.Gravada + x.Exenta), normal);
            }
            Separador();
            DosColumnas("TOTAL", Lienzo.Gs(f.Total), titulo);
            DosColumnas("Exentas", Lienzo.Gs(f.Detalles.Sum(x => x.Exenta)), normal);
            DosColumnas("Gravadas 10%", Lienzo.Gs(f.Detalles.Sum(x => x.Gravada)), normal);
            DosColumnas("IVA 10%", Lienzo.Gs(f.Iva), normal);
            if (f.Estado == EstadoFactura.Pendiente && f.Pagado > 0)
            {
                DosColumnas("Pagado", Lienzo.Gs(f.Pagado), normal);
                DosColumnas("Saldo", Lienzo.Gs(f.Saldo), negrita);
            }
            Separador();
            Centrado(f.Estado == EstadoFactura.Anulada ? "*** ANULADA ***" : "¡Gracias por su preferencia!", negrita);
            e.HasMorePages = false;
        };
    }

    #endregion
}
