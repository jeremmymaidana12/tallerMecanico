using System.Data;
using TallerMecanico.Datos;
using TallerMecanico.Modelos;

namespace TallerMecanico.Servicios;

/// <summary>Filtros del listado de facturas; null = sin filtrar.</summary>
public sealed class FiltroFacturas
{
    public DateTime? Desde { get; set; }
    public EstadoFactura? Estado { get; set; }
    /// <summary>Origen: Facturar.TablaOrdenes o Facturar.TablaVentas.</summary>
    public string? Tabla { get; set; }
    public int? IdSucursal { get; set; }
}

/// <summary>Datos de la empresa, la sucursal y el cliente que van impresos en la factura.</summary>
public sealed record DatosImpresionFactura(
    string Empresa, string? Ruc, string? DireccionEmpresa,
    string Sucursal, string? DireccionSucursal, string? Timbrado,
    string Cliente, string? DocumentoCliente, string? DireccionCliente,
    string Origen);

/// <summary>
/// Consulta, cobro y anulacion de facturas (las facturas se emiten con Facturar, desde una orden o una venta).
/// Todo se limita a la empresa del usuario conectado.
/// </summary>
public sealed class FacturaService
{
    /// <summary>Metodos de pago que se ofrecen al registrar un pago.</summary>
    public static readonly string[] MetodosPago =
        ["Efectivo", "Tarjeta de débito", "Tarjeta de crédito", "Transferencia", "Cheque"];

    /// <summary>Listado. Los alias son los titulos; las columnas de dos renglones se separan con un salto.</summary>
    public DataTable Listar(FiltroFacturas filtro) => Db.ConsultarTabla(@"
        SELECT f.id,
               CONCAT(f.nro_factura, '\n', DATE_FORMAT(f.fecha_emision, '%d/%m/%Y %H:%i'))  AS `Factura / Fecha`,
               CONCAT(COALESCE(CONCAT(c.apellido, ', ', c.nombre), '(sin cliente)'), '\n',
                      COALESCE(CONCAT(c.nro_documento, IF(COALESCE(c.dv, '') = '', '', CONCAT('-', c.dv))), '')) AS `Cliente / RUC`,
               CONCAT(IF(f.tabla = 'ordenes_trabajo', 'Orden de trabajo', 'Venta'), '\n#', f.id_tabla)        AS `Origen`,
               CONCAT(f.estado, '')                                                          AS `Estado`,
               f.total                                                                       AS `Total`,
               ''                                                                            AS `Acciones`,
               COALESCE(p.pagado, 0)                                                         AS pagado,
               IF(f.estado = 'Pendiente', GREATEST(f.total - COALESCE(p.pagado, 0), 0), 0)   AS saldo,
               f.tabla, f.id_tabla, f.nro_factura, COALESCE(s.nombre, '')                    AS sucursal
          FROM facturas f
     LEFT JOIN clientes c   ON c.id = f.id_cliente
     LEFT JOIN sucursales s ON s.id = f.id_sucursal
     LEFT JOIN (SELECT id_factura, SUM(monto) AS pagado FROM pagos GROUP BY id_factura) p ON p.id_factura = f.id
         WHERE f.id_empresa = @empresa
           AND (@desde IS NULL OR f.fecha_emision >= @desde)
           AND (@estado IS NULL OR f.estado = @estado)
           AND (@tabla IS NULL OR f.tabla = @tabla)
           AND (@sucursal IS NULL OR f.id_sucursal = @sucursal)
      ORDER BY f.id DESC",
        Db.P("@empresa", Sesion.IdEmpresa), Db.P("@desde", filtro.Desde), Db.P("@estado", filtro.Estado?.ATexto()),
        Db.P("@tabla", filtro.Tabla), Db.P("@sucursal", filtro.IdSucursal));

    /// <summary>Factura con su detalle y lo pagado, o null si no existe (o es de otra empresa).</summary>
    public Factura? Obtener(long id)
    {
        var t = Db.ConsultarTabla(@"
            SELECT f.*, (SELECT COALESCE(SUM(monto), 0) FROM pagos p WHERE p.id_factura = f.id) AS pagado
              FROM facturas f
             WHERE f.id = @id AND f.id_empresa = @empresa", Db.P("@id", id), Db.P("@empresa", Sesion.IdEmpresa));
        if (t.Rows.Count == 0) return null;
        var f = t.Rows[0];
        var factura = new Factura
        {
            Id = Convert.ToInt64(f["id"]),
            Tabla = Convert.ToString(f["tabla"]) ?? "",
            IdTabla = Convert.ToInt64(f["id_tabla"]),
            IdCliente = f["id_cliente"] is DBNull ? null : Convert.ToInt32(f["id_cliente"]),
            IdEmpresa = Convert.ToInt32(f["id_empresa"]),
            IdSucursal = Convert.ToInt32(f["id_sucursal"]),
            NroFactura = Convert.ToString(f["nro_factura"]) ?? "",
            Total = Convert.ToDecimal(f["total"]),
            Iva = Convert.ToDecimal(f["iva"]),
            Estado = Estados.Desde<EstadoFactura>(Convert.ToString(f["estado"])),
            FechaEmision = Convert.ToDateTime(f["fecha_emision"]),
            Pagado = Convert.ToDecimal(f["pagado"])
        };
        foreach (DataRow d in Db.ConsultarTabla(
                     "SELECT * FROM factura_detalle WHERE id_factura = @id ORDER BY id", Db.P("@id", id)).Rows)
        {
            factura.Detalles.Add(new FacturaDetalle
            {
                Id = Convert.ToInt64(d["id"]),
                IdFactura = id,
                TipoItem = Estados.Desde<TipoItemFactura>(Convert.ToString(d["tipo_item"])),
                Descripcion = Convert.ToString(d["descripcion"]) ?? "",
                Cantidad = Convert.ToDecimal(d["cantidad"]),
                Precio = Convert.ToDecimal(d["precio"]),
                Gravada = d["gravada"] is DBNull ? 0 : Convert.ToDecimal(d["gravada"]),
                Exenta = d["exenta"] is DBNull ? 0 : Convert.ToDecimal(d["exenta"])
            });
        }
        return factura;
    }

    /// <summary>Factura vigente (no anulada) de una orden o venta, o null si no tiene.</summary>
    public Factura? ObtenerVigente(string tabla, long idTabla) =>
        Db.Escalar(@"
            SELECT id FROM facturas
             WHERE tabla = @tabla AND id_tabla = @id AND estado <> 'Anulada' AND id_empresa = @empresa
             ORDER BY id DESC LIMIT 1",
            Db.P("@tabla", tabla), Db.P("@id", idTabla), Db.P("@empresa", Sesion.IdEmpresa)) is { } id
            ? Obtener(Convert.ToInt64(id))
            : null;

    /// <summary>Empresa, sucursal y cliente de la factura, para imprimirla.</summary>
    public DatosImpresionFactura DatosImpresion(Factura factura)
    {
        var t = Db.ConsultarTabla(@"
            SELECT e.nombre AS empresa, e.ruc, e.direccion AS dir_empresa,
                   s.nombre AS sucursal, s.direccion AS dir_sucursal, s.timbrado,
                   CONCAT(c.nombre, ' ', c.apellido) AS cliente,
                   CONCAT(c.nro_documento, IF(COALESCE(c.dv, '') = '', '', CONCAT('-', c.dv))) AS documento,
                   c.direccion AS dir_cliente
              FROM facturas f
              JOIN empresas e    ON e.id = f.id_empresa
              JOIN sucursales s  ON s.id = f.id_sucursal
         LEFT JOIN clientes c    ON c.id = f.id_cliente
             WHERE f.id = @id", Db.P("@id", factura.Id));
        if (t.Rows.Count == 0) throw new InvalidOperationException("La factura ya no existe. Actualizá la pantalla.");
        var f = t.Rows[0];
        string? Valor(string columna) => f[columna] is DBNull ? null : Convert.ToString(f[columna]);
        return new DatosImpresionFactura(
            Valor("empresa") ?? "", Valor("ruc"), Valor("dir_empresa"),
            Valor("sucursal") ?? "", Valor("dir_sucursal"), Valor("timbrado"),
            Valor("cliente") ?? "Sin nombre", Valor("documento"), Valor("dir_cliente"),
            $"{Facturar.Para(factura.Tabla).NombreOrigen} #{factura.IdTabla}");
    }

    /// <summary>Pagos de la factura (fecha, monto, metodo, observacion).</summary>
    public DataTable ListarPagos(long idFactura) => Db.ConsultarTabla(@"
        SELECT p.fecha_pago, p.monto, COALESCE(p.metodo_pago, '') AS metodo, COALESCE(p.observacion, '') AS observacion
          FROM pagos p
          JOIN facturas f ON f.id = p.id_factura
         WHERE p.id_factura = @id AND f.id_empresa = @empresa
      ORDER BY p.id", Db.P("@id", idFactura), Db.P("@empresa", Sesion.IdEmpresa));

    /// <summary>
    /// Registra un pago (puede ser parcial). Cuando lo pagado cubre el total, la factura pasa a Pagada.
    /// Devuelve el estado en que queda la factura.
    /// </summary>
    public EstadoFactura RegistrarPago(long idFactura, decimal monto, string metodo, string? observacion) =>
        Db.EnTransaccion(tx =>
        {
            Sesion.ExigirModulo(Modulos.Facturas);
            var t = Db.ConsultarTabla(tx, @"
                SELECT total, estado FROM facturas WHERE id = @id AND id_empresa = @empresa FOR UPDATE",
                Db.P("@id", idFactura), Db.P("@empresa", Sesion.IdEmpresa));
            Exigir(t.Rows.Count > 0, "La factura ya no existe. Actualizá la pantalla.");
            var estado = Estados.Desde<EstadoFactura>(Convert.ToString(t.Rows[0]["estado"]));
            Exigir(estado == EstadoFactura.Pendiente, $"La factura está {estado.ATexto()}: no se le pueden registrar pagos.");
            Exigir(monto > 0, "El monto del pago tiene que ser mayor a cero.");
            Exigir(!string.IsNullOrWhiteSpace(metodo), "Elegí el método de pago.");

            var total = Convert.ToDecimal(t.Rows[0]["total"]);
            var pagado = Convert.ToDecimal(Db.Escalar(tx,
                "SELECT COALESCE(SUM(monto), 0) FROM pagos WHERE id_factura = @id", Db.P("@id", idFactura)));
            var saldo = total - pagado;
            Exigir(monto <= saldo, $"El pago supera el saldo pendiente ({saldo:N0}).");

            Db.Insertar(tx, @"
                INSERT INTO pagos (id_factura, fecha_pago, monto, metodo_pago, observacion)
                VALUES (@id, NOW(), @monto, @metodo, @obs)",
                Db.P("@id", idFactura), Db.P("@monto", monto), Db.P("@metodo", metodo.Trim()),
                Db.P("@obs", string.IsNullOrWhiteSpace(observacion) ? null : observacion.Trim()));

            if (pagado + monto < total) return EstadoFactura.Pendiente;
            Db.Ejecutar(tx, "UPDATE facturas SET estado = 'Pagada' WHERE id = @id", Db.P("@id", idFactura));
            return EstadoFactura.Pagada;
        });

    /// <summary>
    /// Anula solo la factura: la orden o la venta quedan sin factura vigente y se pueden volver a facturar.
    /// Los pagos registrados quedan como historial.
    /// </summary>
    public void Anular(long idFactura) => Db.EnTransaccion(tx =>
    {
        Sesion.ExigirModulo(Modulos.Facturas);
        var estado = Db.Escalar(tx, "SELECT estado FROM facturas WHERE id = @id AND id_empresa = @empresa FOR UPDATE",
            Db.P("@id", idFactura), Db.P("@empresa", Sesion.IdEmpresa));
        Exigir(estado is not null, "La factura ya no existe. Actualizá la pantalla.");
        Exigir(Convert.ToString(estado) != EstadoFactura.Anulada.ATexto(), "La factura ya está anulada.");
        return Db.Ejecutar(tx, "UPDATE facturas SET estado = 'Anulada' WHERE id = @id", Db.P("@id", idFactura));
    });

    private static void Exigir(bool condicion, string mensaje)
    {
        if (!condicion) throw new InvalidOperationException(mensaje);
    }
}
