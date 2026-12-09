namespace TallerMecanico.Modelos;

/// <summary>
/// Representa una fila de la tabla facturas con su detalle.
/// Es polimorfica: (Tabla, IdTabla) indica de donde salio, una orden de trabajo o una venta.
/// </summary>
public sealed class Factura : EntidadBase
{
    /// <summary>Tabla de origen: "ordenes_trabajo" o "ventas_cabecera" (ver Facturar.Tabla).</summary>
    public string Tabla { get; set; } = "";
    /// <summary>Id del registro de origen dentro de Tabla.</summary>
    public long IdTabla { get; set; }
    public int? IdCliente { get; set; }
    public int IdEmpresa { get; set; }
    public int IdSucursal { get; set; }
    /// <summary>Ej.: 001-001-0000087 (punto de expedicion de la sucursal + numero).</summary>
    public string NroFactura { get; set; } = "";
    public decimal Total { get; set; }
    /// <summary>IVA incluido en el total (10%: gravada / 11).</summary>
    public decimal Iva { get; set; }
    public EstadoFactura Estado { get; set; } = EstadoFactura.Pendiente;
    public DateTime FechaEmision { get; set; } = DateTime.Now;

    public List<FacturaDetalle> Detalles { get; set; } = [];

    /// <summary>Suma de los pagos registrados (tabla pagos; no se guarda en facturas).</summary>
    public decimal Pagado { get; set; }
    public decimal Saldo => Math.Max(0, Total - Pagado);

    /// <summary>Recalcula total e IVA sumando el detalle.</summary>
    public void CalcularTotales()
    {
        Total = Detalles.Sum(d => d.Gravada + d.Exenta);
        Iva = Detalles.Sum(d => d.Iva);
    }
}

/// <summary>Fila de factura_detalle.</summary>
public sealed class FacturaDetalle : EntidadBase
{
    /// <summary>El precio ya incluye IVA 10%: el impuesto es importe / 11.</summary>
    private const decimal DivisorIva = 11m;

    public long IdFactura { get; set; }
    public TipoItemFactura TipoItem { get; set; }
    public string Descripcion { get; set; } = "";
    public decimal Cantidad { get; set; } = 1;
    public decimal Precio { get; set; }
    /// <summary>Importe gravado con IVA 10% (IVA incluido).</summary>
    public decimal Gravada { get; set; }
    public decimal Exenta { get; set; }

    public decimal Iva => Math.Round(Gravada / DivisorIva, 2, MidpointRounding.AwayFromZero);

    /// <summary>Crea una linea calculando gravada o exenta a partir de cantidad y precio.</summary>
    public static FacturaDetalle Crear(TipoItemFactura tipo, string descripcion, decimal cantidad, decimal precio, bool exenta = false)
    {
        var importe = Math.Round(cantidad * precio, 2, MidpointRounding.AwayFromZero);
        return new FacturaDetalle
        {
            TipoItem = tipo,
            Descripcion = descripcion,
            Cantidad = cantidad,
            Precio = precio,
            Gravada = exenta ? 0 : importe,
            Exenta = exenta ? importe : 0
        };
    }
}
