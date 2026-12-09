using System.Data;
using MySqlConnector;
using TallerMecanico.Datos;

namespace TallerMecanico.Servicios;

/// <summary>Codigos de la tabla modulos (columna codigo). Se usan en el menu y en los services.</summary>
public static class Modulos
{
    public const string Ordenes = "ordenes";
    public const string Vehiculos = "vehiculos";
    public const string Clientes = "clientes";
    /// <summary>Marcas, modelos y categorias.</summary>
    public const string Catalogos = "catalogos";
    public const string Articulos = "articulos";
    public const string Ventas = "ventas";
    public const string Facturas = "facturas";
}

/// <summary>Modulos que cada empresa tiene habilitados (tablas modulos y empresa_modulos).</summary>
public sealed class ModuloService
{
    /// <summary>
    /// Todos los modulos con su estado para la empresa (id, codigo, nombre, habilitado).
    /// Con idEmpresa null (empresa nueva) vienen todos habilitados.
    /// </summary>
    public DataTable ListarConEstado(long? idEmpresa) => Db.ConsultarTabla(@"
        SELECT m.id, m.codigo, m.nombre,
               IF(@empresa IS NULL, 1, COALESCE(em.habilitado, 0)) AS habilitado
          FROM modulos m
     LEFT JOIN empresa_modulos em ON em.id_modulo = m.id AND em.id_empresa = @empresa
      ORDER BY m.orden, m.id", Db.P("@empresa", idEmpresa));

    /// <summary>Codigos habilitados para la empresa (se cargan al iniciar sesion).</summary>
    public HashSet<string> Habilitados(int idEmpresa)
    {
        var tabla = Db.ConsultarTabla(@"
            SELECT m.codigo
              FROM empresa_modulos em
              JOIN modulos m ON m.id = em.id_modulo
             WHERE em.id_empresa = @empresa AND em.habilitado = 1", Db.P("@empresa", idEmpresa));
        return tabla.Rows.Cast<DataRow>()
            .Select(f => Convert.ToString(f["codigo"]) ?? "")
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Deja habilitados solo los modulos indicados; los demas quedan deshabilitados.</summary>
    public void Guardar(long idEmpresa, IEnumerable<int> habilitados, MySqlTransaction tx)
    {
        var ids = habilitados.Distinct().ToList();
        var lista = ids.Count == 0 ? "NULL" : string.Join(", ", ids);
        Db.Ejecutar(tx, $@"
            INSERT INTO empresa_modulos (id_empresa, id_modulo, habilitado)
            SELECT @empresa, m.id, IF(m.id IN ({lista}), 1, 0) FROM modulos m
            ON DUPLICATE KEY UPDATE habilitado = VALUES(habilitado)", Db.P("@empresa", idEmpresa));
    }

    /// <summary>Habilita todos los modulos (empresa recien creada).</summary>
    public void HabilitarTodos(long idEmpresa, MySqlTransaction tx) => Db.Ejecutar(tx, @"
        INSERT INTO empresa_modulos (id_empresa, id_modulo, habilitado)
        SELECT @empresa, m.id, 1 FROM modulos m
        ON DUPLICATE KEY UPDATE habilitado = 1", Db.P("@empresa", idEmpresa));
}
