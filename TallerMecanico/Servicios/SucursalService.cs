using System.Data;
using MySqlConnector;
using TallerMecanico.Datos;
using TallerMecanico.Modelos;

namespace TallerMecanico.Servicios;

public class SucursalService : ServicioBase<Sucursal>
{
    protected override string Tabla => "sucursales";
    protected override bool PorEmpresa => true;
    protected override IReadOnlyList<(string Tabla, string Columna)> Referencias => [("ventas_cabecera", "id_sucursal")];

    protected override IReadOnlyDictionary<string, object?> Columnas(Sucursal s) => new Dictionary<string, object?>
    {
        ["id_empresa"] = s.IdEmpresa,
        ["nombre"] = s.Nombre,
        ["direccion"] = s.Direccion,
        ["timbrado"] = s.Timbrado,
        ["punto_expedicion"] = s.PuntoExpedicion,
        ["ultimo_numero"] = s.UltimoNumero
    };

    protected override Sucursal Mapear(DataRow f) => new()
    {
        Id = Convert.ToInt64(f["id"]),
        IdEmpresa = Entero(f, "id_empresa"),
        Nombre = Texto(f, "nombre"),
        Direccion = TextoONulo(f, "direccion"),
        Timbrado = TextoONulo(f, "timbrado"),
        PuntoExpedicion = TextoONulo(f, "punto_expedicion"),
        UltimoNumero = EnteroONulo(f, "ultimo_numero") ?? 0
    };

    protected override void Validar(Sucursal s)
    {
        Exigir(!string.IsNullOrWhiteSpace(s.Nombre), "Ingresá el nombre de la sucursal.");
        Exigir(s.IdEmpresa > 0, "Seleccioná la empresa de la sucursal.");
    }

    /// <summary>Una empresa siempre tiene que quedar con al menos una sucursal.</summary>
    public override void Eliminar(long id, MySqlTransaction tx)
    {
        var restantes = Db.Escalar(tx, @"
            SELECT COUNT(*) FROM sucursales
             WHERE id_empresa = (SELECT id_empresa FROM sucursales WHERE id = @id)", Db.P("@id", id));
        Exigir(Convert.ToInt64(restantes) != 1,
            "Es la única sucursal de la empresa. Para quitarla, eliminá la empresa.");
        base.Eliminar(id, tx);
    }

    /// <summary>Las de la empresa del usuario, con la empresa en la descripcion.</summary>
    public DataTable ListarTodas() => Db.ConsultarTabla(@"
        SELECT s.id, s.id_empresa, s.nombre, CONCAT(s.nombre, '  -  ', e.nombre) AS descripcion
          FROM sucursales s
          JOIN empresas e ON e.id = s.id_empresa
         WHERE s.id_empresa = @empresa
      ORDER BY s.id", Db.P("@empresa", Sesion.IdEmpresa));

    public DataTable ListarCombo(int idEmpresa) => Db.ConsultarTabla(
        "SELECT id, nombre AS descripcion FROM sucursales WHERE id_empresa = @empresa ORDER BY nombre",
        Db.P("@empresa", idEmpresa));
}
