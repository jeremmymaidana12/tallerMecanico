using System.Data;
using MySqlConnector;
using TallerMecanico.Datos;
using TallerMecanico.Modelos;

namespace TallerMecanico.Servicios;

/// <summary>
/// Empresas que usan el sistema. Solo el administrador del sistema puede crearlas, editarlas
/// (incluidos sus modulos habilitados) o eliminarlas.
/// </summary>
public class EmpresaService : ServicioBase<Empresa>
{
    private readonly ModuloService _modulos = new();

    protected override string Tabla => "empresas";

    /// <summary>Tablas que impiden eliminar la empresa: si tiene datos, conviene desactivarla.</summary>
    protected override IReadOnlyList<(string Tabla, string Columna)> Referencias =>
    [
        ("empleados", "id_empresa"), ("clientes", "id_empresa"), ("vehiculos", "id_empresa"),
        ("ordenes_trabajo", "id_empresa"), ("ventas_cabecera", "id_empresa"), ("facturas", "id_empresa"),
        ("articulos", "id_empresa"), ("categorias", "id_empresa"), ("servicios", "id_empresa")
    ];

    protected override IReadOnlyDictionary<string, object?> Columnas(Empresa e) => new Dictionary<string, object?>
    {
        ["nombre"] = e.Nombre,
        ["ruc"] = e.Ruc,
        ["direccion"] = e.Direccion,
        ["correo"] = e.Correo,
        ["rubro"] = e.Rubro,
        ["img_url"] = e.ImgUrl,
        ["activa"] = e.Activa
    };

    protected override Empresa Mapear(DataRow f) => new()
    {
        Id = Convert.ToInt64(f["id"]),
        Nombre = Texto(f, "nombre"),
        Ruc = TextoONulo(f, "ruc"),
        Direccion = TextoONulo(f, "direccion"),
        Correo = TextoONulo(f, "correo"),
        Rubro = TextoONulo(f, "rubro"),
        ImgUrl = TextoONulo(f, "img_url"),
        Activa = f["activa"] is not DBNull && Convert.ToBoolean(f["activa"])
    };

    protected override void Validar(Empresa e) =>
        Exigir(!string.IsNullOrWhiteSpace(e.Nombre), "Ingresá el nombre de la empresa.");

    /// <summary>Nombre de la sucursal que se crea sola con cada empresa nueva.</summary>
    public const string NombreCasaCentral = "Casa Central";

    /// <summary>
    /// Alta completa de una empresa, todo en una transaccion: la empresa, su Casa Central,
    /// los modulos habilitados y su primer usuario (con rol Administrador de la empresa).
    /// </summary>
    public long Alta(Empresa e, IEnumerable<int> modulos, Empleado administrador)
    {
        var idRol = AutenticacionService.IdRolAdministrador();
        return Db.EnTransaccion(tx =>
        {
            var id = Crear(e, tx);
            _modulos.Guardar(id, modulos, tx);

            administrador.IdEmpresa = (int)id;
            administrador.IdSucursal = Convert.ToInt32(Db.Escalar(tx,
                "SELECT MIN(id) FROM sucursales WHERE id_empresa = @e", Db.P("@e", id)));
            administrador.IdTipoEmpleado = idRol;
            administrador.Activo = true;
            new EmpleadoService().Crear(administrador, tx);
            return id;
        });
    }

    /// <summary>Guarda los datos de la empresa y sus modulos habilitados.</summary>
    public void Modificar(Empresa e, IEnumerable<int> modulos) => Db.EnTransaccion(tx =>
    {
        Editar(e, tx);
        _modulos.Guardar(e.Id, modulos, tx);
        return 0;
    });

    /// <summary>Crea la empresa y, en la misma transaccion, su sucursal Casa Central con todos los modulos.</summary>
    public override long Crear(Empresa e, MySqlTransaction tx)
    {
        ExigirAdminSistema();
        var id = base.Crear(e, tx);
        new SucursalService().Crear(new Sucursal
        {
            IdEmpresa = (int)id,
            Nombre = NombreCasaCentral,
            Direccion = e.Direccion,
            PuntoExpedicion = "001-001"
        }, tx);
        _modulos.HabilitarTodos(id, tx);
        return id;
    }

    public override void Editar(Empresa e, MySqlTransaction tx)
    {
        ExigirAdminSistema();
        Exigir(e.Activa || e.Id != Sesion.IdEmpresa, "No podés desactivar la empresa con la que ingresaste.");
        base.Editar(e, tx);
    }

    /// <summary>Borra la empresa junto con sus sucursales y modulos (si no tiene datos cargados).</summary>
    public override void Eliminar(long id, MySqlTransaction tx)
    {
        ExigirAdminSistema();
        Exigir(id != Sesion.IdEmpresa, "No podés eliminar la empresa con la que ingresaste.");
        foreach (var (tabla, columna) in Referencias)
        {
            var cantidad = Db.Escalar(tx, $"SELECT COUNT(*) FROM {tabla} WHERE {columna} = @id", Db.P("@id", id));
            Exigir(Convert.ToInt64(cantidad) == 0,
                $"No se puede eliminar porque tiene registros en {tabla}. Desactivala en su lugar.");
        }
        Db.Ejecutar(tx, "DELETE FROM empresa_modulos WHERE id_empresa = @id", Db.P("@id", id));
        Db.Ejecutar(tx, "DELETE FROM sucursales WHERE id_empresa = @id", Db.P("@id", id));
        base.Eliminar(id, tx);
    }

    public DataTable ListarCombo() => Db.ConsultarTabla(
        "SELECT id, nombre AS descripcion FROM empresas ORDER BY nombre");

    /// <summary>Solo la empresa del usuario conectado (para los combos que no dejan elegir otra).</summary>
    public DataTable ListarComboActual() => Db.ConsultarTabla(
        "SELECT id, nombre AS descripcion FROM empresas WHERE id = @id", Db.P("@id", Sesion.IdEmpresa));

    /// <summary>Con sesion iniciada, solo el administrador del sistema maneja empresas.</summary>
    private static void ExigirAdminSistema() =>
        Exigir(Sesion.Actual is null || Sesion.EsAdminSistema,
            "Solo el administrador del sistema puede dar de alta o modificar empresas.");
}
