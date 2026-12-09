using System.Data;
using MySqlConnector;
using TallerMecanico.Datos;
using TallerMecanico.Modelos;

namespace TallerMecanico.Servicios;

/// <summary>
/// Emision de facturas. Es polimorfica: cada origen (orden de trabajo, venta) es una subclase
/// que sabe leer sus datos; la numeracion, el guardado y la anulacion son comunes y estan aca.
///
/// La factura guarda de donde salio en facturas.tabla + facturas.id_tabla.
/// Para sumar otro origen: heredar, indicar Tabla, Describir y LeerOrigen, y agregarlo en Para().
/// </summary>
public abstract class Facturar
{
    public const string TablaOrdenes = "ordenes_trabajo";
    public const string TablaVentas = "ventas_cabecera";

    /// <summary>Valor de facturas.tabla para este origen.</summary>
    public abstract string Tabla { get; }

    /// <summary>Nombre del origen para mostrar. Ej.: "Orden de trabajo".</summary>
    public abstract string NombreOrigen { get; }

    /// <summary>Texto para los mensajes. Ej.: "La orden #12".</summary>
    protected abstract string Describir(long idOrigen);

    /// <summary>Estado con el que nace la factura (una venta completada ya esta cobrada).</summary>
    protected virtual EstadoFactura EstadoInicial => EstadoFactura.Pendiente;

    /// <summary>Lo que cada origen aporta a la factura.</summary>
    protected sealed record DatosOrigen(int IdEmpresa, int IdSucursal, int? IdCliente, List<FacturaDetalle> Lineas);

    /// <summary>
    /// Lee (y bloquea con FOR UPDATE) el registro de origen con sus lineas.
    /// Lanza InvalidOperationException si en su estado actual no se puede facturar.
    /// </summary>
    protected abstract DatosOrigen LeerOrigen(long idOrigen, MySqlTransaction tx);

    /// <summary>Devuelve la subclase que corresponde a facturas.tabla.</summary>
    public static Facturar Para(string tabla) => tabla switch
    {
        TablaOrdenes => new FacturarOrdenTrabajo(),
        TablaVentas => new FacturarVenta(),
        _ => throw new ArgumentException($"«{tabla}» no es un origen de factura válido.", nameof(tabla))
    };

    /// <summary>Emite la factura del registro indicado en su propia transaccion.</summary>
    public Factura Emitir(long idOrigen) => Db.EnTransaccion(tx => Emitir(idOrigen, tx));

    /// <summary>Emite la factura dentro de una transaccion abierta (ej.: al guardar la venta).</summary>
    public Factura Emitir(long idOrigen, MySqlTransaction tx)
    {
        Sesion.ExigirModulo(Modulos.Facturas);
        var origen = LeerOrigen(idOrigen, tx);
        Exigir(Sesion.Actual is null || origen.IdEmpresa == Sesion.IdEmpresa,
            $"{Describir(idOrigen)} no pertenece a tu empresa.");
        var existente = NumeroActivo(idOrigen, tx);
        Exigir(existente is null, $"{Describir(idOrigen)} ya tiene la factura {existente}.");
        Exigir(origen.Lineas.Count > 0, $"{Describir(idOrigen)} no tiene nada para facturar.");

        var factura = new Factura
        {
            Tabla = Tabla,
            IdTabla = idOrigen,
            IdCliente = origen.IdCliente,
            IdEmpresa = origen.IdEmpresa,
            IdSucursal = origen.IdSucursal,
            Estado = EstadoInicial,
            FechaEmision = DateTime.Now,
            Detalles = origen.Lineas
        };
        factura.CalcularTotales();
        factura.NroFactura = SiguienteNumero(origen.IdSucursal, tx);

        factura.Id = Db.Insertar(tx, @"
            INSERT INTO facturas (tabla, id_tabla, id_cliente, id_sucursal, id_empresa, nro_factura,
                                  total, iva, estado, fecha_emision)
            VALUES (@tabla, @id_tabla, @cliente, @sucursal, @empresa, @nro, @total, @iva, @estado, @fecha)",
            Db.P("@tabla", factura.Tabla), Db.P("@id_tabla", factura.IdTabla), Db.P("@cliente", factura.IdCliente),
            Db.P("@sucursal", factura.IdSucursal), Db.P("@empresa", factura.IdEmpresa), Db.P("@nro", factura.NroFactura),
            Db.P("@total", factura.Total), Db.P("@iva", factura.Iva), Db.P("@estado", factura.Estado.ATexto()),
            Db.P("@fecha", factura.FechaEmision));

        foreach (var d in factura.Detalles)
        {
            d.IdFactura = factura.Id;
            d.Id = Db.Insertar(tx, @"
                INSERT INTO factura_detalle (id_factura, tipo_item, descripcion, cantidad, precio, gravada, exenta)
                VALUES (@factura, @tipo, @descripcion, @cantidad, @precio, @gravada, @exenta)",
                Db.P("@factura", d.IdFactura), Db.P("@tipo", d.TipoItem.ATexto()), Db.P("@descripcion", d.Descripcion),
                Db.P("@cantidad", d.Cantidad), Db.P("@precio", d.Precio), Db.P("@gravada", d.Gravada),
                Db.P("@exenta", d.Exenta));
        }
        AlEmitir(factura, tx);
        return factura;
    }

    /// <summary>Lo que cada origen hace despues de emitir (ej.: la venta registra que ya se cobro).</summary>
    protected virtual void AlEmitir(Factura factura, MySqlTransaction tx) { }

    /// <summary>Registra un pago de la factura en la tabla pagos.</summary>
    protected static void RegistrarPago(MySqlTransaction tx, long idFactura, decimal monto, string metodo, string? observacion) =>
        Db.Insertar(tx, @"
            INSERT INTO pagos (id_factura, fecha_pago, monto, metodo_pago, observacion)
            VALUES (@factura, NOW(), @monto, @metodo, @obs)",
            Db.P("@factura", idFactura), Db.P("@monto", monto), Db.P("@metodo", metodo), Db.P("@obs", observacion));

    /// <summary>Numero de la factura vigente (no anulada) del registro, o null si no tiene.</summary>
    public string? NumeroActivo(long idOrigen, MySqlTransaction tx) => Db.Escalar(tx, @"
        SELECT nro_factura FROM facturas
         WHERE tabla = @tabla AND id_tabla = @id AND estado <> 'Anulada'
         ORDER BY id DESC LIMIT 1", Db.P("@tabla", Tabla), Db.P("@id", idOrigen)) is { } nro ? Convert.ToString(nro) : null;

    /// <summary>True si el registro tiene alguna factura, incluso anulada (entonces no se puede eliminar).</summary>
    public bool TieneFacturas(long idOrigen, MySqlTransaction tx) => Convert.ToInt64(Db.Escalar(tx,
        "SELECT COUNT(*) FROM facturas WHERE tabla = @tabla AND id_tabla = @id",
        Db.P("@tabla", Tabla), Db.P("@id", idOrigen))) > 0;

    /// <summary>Anula la factura vigente del registro (al cancelar la orden o anular la venta).</summary>
    public int AnularDe(long idOrigen, MySqlTransaction tx) => Db.Ejecutar(tx, @"
        UPDATE facturas SET estado = 'Anulada'
         WHERE tabla = @tabla AND id_tabla = @id AND estado <> 'Anulada'",
        Db.P("@tabla", Tabla), Db.P("@id", idOrigen));

    /// <summary>
    /// Siguiente numero de la sucursal: "punto de expedicion-0000000". Bloquea la sucursal para que dos
    /// facturas simultaneas no tomen el mismo numero, y saltea los que ya esten usados.
    /// </summary>
    private static string SiguienteNumero(int idSucursal, MySqlTransaction tx)
    {
        var sucursal = Db.ConsultarTabla(tx,
            "SELECT punto_expedicion, ultimo_numero FROM sucursales WHERE id = @id FOR UPDATE", Db.P("@id", idSucursal));
        Exigir(sucursal.Rows.Count > 0, "La sucursal de la factura no existe.");
        var punto = sucursal.Rows[0]["punto_expedicion"] is string p && p.Trim().Length > 0 ? p.Trim() : "001-001";
        var numero = sucursal.Rows[0]["ultimo_numero"] is DBNull ? 0 : Convert.ToInt32(sucursal.Rows[0]["ultimo_numero"]);

        string nro;
        do
        {
            numero++;
            nro = $"{punto}-{numero:D7}";
        } while (Convert.ToInt64(Db.Escalar(tx, "SELECT COUNT(*) FROM facturas WHERE id_sucursal = @s AND nro_factura = @n",
                     Db.P("@s", idSucursal), Db.P("@n", nro))) > 0);

        Db.Ejecutar(tx, "UPDATE sucursales SET ultimo_numero = @n WHERE id = @id", Db.P("@n", numero), Db.P("@id", idSucursal));
        return nro;
    }

    protected static void Exigir(bool condicion, string mensaje)
    {
        if (!condicion) throw new InvalidOperationException(mensaje);
    }
}

/// <summary>Factura de una orden de trabajo: sus servicios y articulos. Solo si esta Finalizada o Entregada.</summary>
public sealed class FacturarOrdenTrabajo : Facturar
{
    public override string Tabla => TablaOrdenes;

    public override string NombreOrigen => "Orden de trabajo";

    protected override string Describir(long idOrigen) => $"La orden #{idOrigen}";

    protected override DatosOrigen LeerOrigen(long idOrigen, MySqlTransaction tx)
    {
        var t = Db.ConsultarTabla(tx, @"
            SELECT o.estado, o.id_empresa, v.id_cliente, em.id_sucursal AS sucursal_mecanico
              FROM ordenes_trabajo o
              JOIN vehiculos v      ON v.id = o.id_vehiculo
         LEFT JOIN empleados em     ON em.id = o.id_empleado
             WHERE o.id = @id
               FOR UPDATE", Db.P("@id", idOrigen));
        Exigir(t.Rows.Count > 0, $"{Describir(idOrigen)} ya no existe.");
        var f = t.Rows[0];

        var estado = Estados.Desde<EstadoOrdenTrabajo>(Convert.ToString(f["estado"]));
        Exigir(estado is EstadoOrdenTrabajo.Finalizado or EstadoOrdenTrabajo.Entregado,
            $"{Describir(idOrigen)} está «{estado.ATexto()}»: se factura cuando está Finalizada o Entregada.");

        var idEmpresa = Convert.ToInt32(f["id_empresa"]);
        var lineas = new List<FacturaDetalle>();
        foreach (DataRow s in Db.ConsultarTabla(tx, @"
            SELECT COALESCE(sv.descripcion, 'Servicio') AS descripcion, d.precio
              FROM ordenes_trabajo_servicios d
         LEFT JOIN servicios sv ON sv.id = d.id_servicio
             WHERE d.id_orden = @id
          ORDER BY d.id", Db.P("@id", idOrigen)).Rows)
            lineas.Add(FacturaDetalle.Crear(TipoItemFactura.Servicio, Convert.ToString(s["descripcion"])!,
                1, Convert.ToDecimal(s["precio"])));

        foreach (DataRow a in Db.ConsultarTabla(tx, @"
            SELECT COALESCE(ar.descripcion, 'Artículo') AS descripcion, d.cantidad, d.precio
              FROM ordenes_trabajo_articulos d
         LEFT JOIN articulos ar ON ar.id = d.id_articulo
             WHERE d.id_orden = @id
          ORDER BY d.id", Db.P("@id", idOrigen)).Rows)
            lineas.Add(FacturaDetalle.Crear(TipoItemFactura.Articulo, Convert.ToString(a["descripcion"])!,
                Convert.ToDecimal(a["cantidad"]), Convert.ToDecimal(a["precio"])));

        return new DatosOrigen(idEmpresa, SucursalQueFactura(idEmpresa, f["sucursal_mecanico"], tx),
            Convert.ToInt32(f["id_cliente"]), lineas);
    }

    /// <summary>
    /// La orden no tiene sucursal: factura la del usuario que emite (si es de la misma empresa),
    /// si no la del mecanico, y si no la primera de la empresa.
    /// </summary>
    private static int SucursalQueFactura(int idEmpresa, object sucursalMecanico, MySqlTransaction tx)
    {
        if (Sesion.Actual is { } u && u.IdEmpresa == idEmpresa) return u.IdSucursal;
        if (sucursalMecanico is not DBNull) return Convert.ToInt32(sucursalMecanico);
        return Convert.ToInt32(Db.Escalar(tx, "SELECT MIN(id) FROM sucursales WHERE id_empresa = @e", Db.P("@e", idEmpresa)));
    }
}

/// <summary>Factura de una venta: sus articulos, en la sucursal de la venta. Solo si esta Completada.</summary>
public sealed class FacturarVenta : Facturar
{
    public override string Tabla => TablaVentas;

    public override string NombreOrigen => "Venta";

    protected override string Describir(long idOrigen) => $"La venta #{idOrigen}";

    /// <summary>Una venta completada ya esta cobrada.</summary>
    protected override EstadoFactura EstadoInicial => EstadoFactura.Pagada;

    /// <summary>La venta se cobra en el momento: queda registrado el pago por el total.</summary>
    protected override void AlEmitir(Factura factura, MySqlTransaction tx)
    {
        RegistrarPago(tx, factura.Id, factura.Total, "Contado", $"Venta #{factura.IdTabla}");
        factura.Pagado = factura.Total;
    }

    protected override DatosOrigen LeerOrigen(long idOrigen, MySqlTransaction tx)
    {
        var t = Db.ConsultarTabla(tx, @"
            SELECT estado, id_empresa, id_sucursal, id_cliente
              FROM ventas_cabecera
             WHERE id = @id
               FOR UPDATE", Db.P("@id", idOrigen));
        Exigir(t.Rows.Count > 0, $"{Describir(idOrigen)} ya no existe.");
        var f = t.Rows[0];

        var estado = Estados.Desde<EstadoVenta>(Convert.ToString(f["estado"]));
        Exigir(estado == EstadoVenta.Completado,
            $"{Describir(idOrigen)} está «{estado.ATexto()}»: se factura cuando está Completada.");

        var lineas = new List<FacturaDetalle>();
        foreach (DataRow d in Db.ConsultarTabla(tx, @"
            SELECT COALESCE(a.descripcion, 'Artículo') AS descripcion, d.cantidad, d.precio, d.excentas
              FROM ventas_detalle d
         LEFT JOIN articulos a ON a.id = d.id_articulo
             WHERE d.id_venta = @id
          ORDER BY d.id", Db.P("@id", idOrigen)).Rows)
            lineas.Add(FacturaDetalle.Crear(TipoItemFactura.Articulo, Convert.ToString(d["descripcion"])!,
                Convert.ToDecimal(d["cantidad"]), Convert.ToDecimal(d["precio"]),
                exenta: Convert.ToDecimal(d["excentas"]) > 0));

        return new DatosOrigen(Convert.ToInt32(f["id_empresa"]), Convert.ToInt32(f["id_sucursal"]),
            Convert.ToInt32(f["id_cliente"]), lineas);
    }
}
