using System.Data;
using MySqlConnector;

namespace TallerMecanico.Datos;

/// <summary>
/// Acceso a la base MySQL/MariaDB de XAMPP. Todos los ABM usan esta clase.
/// </summary>
public static class Db
{
    /// <summary>
    /// Conexion por defecto de XAMPP (usuario root sin clave).
    /// Si tu MySQL tiene otra clave/puerto, crea un archivo "conexion.txt"
    /// junto al .csproj con la cadena completa y se usa esa.
    /// </summary>
    public const string CadenaPorDefecto =
        "Server=localhost;Port=3306;Database=taller_mecanico;Uid=root;Pwd=;CharSet=utf8mb4;";

    public static string CadenaConexion { get; set; } = LeerCadena();

    private static string LeerCadena()
    {
        try
        {
            var archivo = Path.Combine(AppContext.BaseDirectory, "conexion.txt");
            if (File.Exists(archivo))
            {
                var texto = File.ReadAllText(archivo).Trim();
                if (texto.Length > 0) return texto;
            }
        }
        catch
        {
            // Si no se puede leer el archivo se usa la cadena por defecto.
        }
        return CadenaPorDefecto;
    }

    public static MySqlConnection AbrirConexion()
    {
        var conexion = new MySqlConnection(CadenaConexion);
        conexion.Open();
        return conexion;
    }

    /// <summary>Crea un parametro; los null se mandan como NULL a la base.</summary>
    public static MySqlParameter P(string nombre, object? valor) => new(nombre, valor ?? DBNull.Value);

    public static DataTable ConsultarTabla(string sql, params MySqlParameter[] parametros)
    {
        using var conexion = AbrirConexion();
        using var comando = CrearComando(conexion, sql, parametros);
        using var lector = comando.ExecuteReader();
        var tabla = new DataTable();
        tabla.Load(lector);
        return tabla;
    }

    public static int Ejecutar(string sql, params MySqlParameter[] parametros)
    {
        using var conexion = AbrirConexion();
        using var comando = CrearComando(conexion, sql, parametros);
        return comando.ExecuteNonQuery();
    }

    /// <summary>Ejecuta un INSERT y devuelve el id autoincremental generado.</summary>
    public static long Insertar(string sql, params MySqlParameter[] parametros)
    {
        using var conexion = AbrirConexion();
        using var comando = CrearComando(conexion, sql, parametros);
        comando.ExecuteNonQuery();
        return comando.LastInsertedId;
    }

    public static object? Escalar(string sql, params MySqlParameter[] parametros)
    {
        using var conexion = AbrirConexion();
        using var comando = CrearComando(conexion, sql, parametros);
        var valor = comando.ExecuteScalar();
        return valor == DBNull.Value ? null : valor;
    }

    /// <summary>Ejecuta todo o nada: si algo falla se deshacen los cambios.</summary>
    public static T EnTransaccion<T>(Func<MySqlTransaction, T> accion)
    {
        using var conexion = AbrirConexion();
        using var tx = conexion.BeginTransaction();
        var resultado = accion(tx);
        tx.Commit(); // sin Commit, el Dispose hace rollback
        return resultado;
    }

    public static DataTable ConsultarTabla(MySqlTransaction tx, string sql, params MySqlParameter[] parametros)
    {
        using var comando = CrearComando(tx, sql, parametros);
        using var lector = comando.ExecuteReader();
        var tabla = new DataTable();
        tabla.Load(lector);
        return tabla;
    }

    public static int Ejecutar(MySqlTransaction tx, string sql, params MySqlParameter[] parametros)
    {
        using var comando = CrearComando(tx, sql, parametros);
        return comando.ExecuteNonQuery();
    }

    public static long Insertar(MySqlTransaction tx, string sql, params MySqlParameter[] parametros)
    {
        using var comando = CrearComando(tx, sql, parametros);
        comando.ExecuteNonQuery();
        return comando.LastInsertedId;
    }

    public static object? Escalar(MySqlTransaction tx, string sql, params MySqlParameter[] parametros)
    {
        using var comando = CrearComando(tx, sql, parametros);
        var valor = comando.ExecuteScalar();
        return valor == DBNull.Value ? null : valor;
    }

    /// <summary>
    /// Crea las tablas nuevas que todavia no esten en la base (se puede correr siempre).
    /// Asi nadie del grupo tiene que acordarse de importar los scripts nuevos.
    /// </summary>
    public static void AsegurarEsquema()
    {
        Ejecutar(@"
            CREATE TABLE IF NOT EXISTS modelos (
                id          INT(11)      NOT NULL AUTO_INCREMENT,
                id_marca    INT(11)      NOT NULL,
                descripcion VARCHAR(100) NOT NULL,
                PRIMARY KEY (id),
                UNIQUE KEY uq_modelo_marca (id_marca, descripcion),
                CONSTRAINT fk_modelos_marca FOREIGN KEY (id_marca) REFERENCES marcas (id)
            ) ENGINE=InnoDB DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_unicode_ci");

        // Los modelos ya escritos en vehiculos pasan a la lista (no duplica).
        Ejecutar(@"
            INSERT IGNORE INTO modelos (id_marca, descripcion)
            SELECT DISTINCT id_marca, TRIM(modelo)
              FROM vehiculos
             WHERE id_marca IS NOT NULL AND COALESCE(TRIM(modelo), '') <> ''");

        // Control de usuarios: fecha del ultimo ingreso y correo unico (es el usuario del login).
        Ejecutar("ALTER TABLE empleados ADD COLUMN IF NOT EXISTS ultimo_acceso DATETIME NULL DEFAULT NULL");
        try
        {
            Ejecutar("CREATE UNIQUE INDEX IF NOT EXISTS uq_empleados_correo ON empleados (correo)");
        }
        catch (MySqlException)
        {
            // Si ya hay correos repetidos no se puede crear: el ABM de usuarios igual lo valida.
        }

        // Scripts de sql/ que van embebidos en el .exe. Cada uno se aplica una sola vez:
        // la consulta indica si su ultimo paso ya esta hecho.
        AplicarScript("multiempresa.sql", @"
            SELECT COUNT(*) FROM information_schema.columns
             WHERE table_schema = DATABASE() AND table_name = 'facturas'
               AND column_name = 'id_empresa' AND is_nullable = 'NO'");
        AplicarScript("facturas_polimorficas.sql", @"
            SELECT COUNT(*) FROM information_schema.columns
             WHERE table_schema = DATABASE() AND table_name = 'factura_detalle'
               AND column_name = 'cantidad' AND data_type = 'decimal'");
    }

    /// <summary>
    /// Ejecuta un script de sql/ embebido en la aplicacion si la consulta de control devuelve 0.
    /// Usa una conexion con AllowUserVariables porque los scripts pueden usar variables (@x).
    /// </summary>
    private static void AplicarScript(string nombre, string consultaAplicado)
    {
        if (Convert.ToInt32(Escalar(consultaAplicado)) > 0) return;

        using var recurso = typeof(Db).Assembly.GetManifestResourceStream(nombre)
            ?? throw new InvalidOperationException($"Falta el script {nombre} dentro de la aplicación.");
        using var lector = new StreamReader(recurso, System.Text.Encoding.UTF8);
        var cadena = new MySqlConnectionStringBuilder(CadenaConexion) { AllowUserVariables = true };
        using var conexion = new MySqlConnection(cadena.ConnectionString);
        conexion.Open();
        using var comando = new MySqlCommand(lector.ReadToEnd(), conexion);
        comando.ExecuteNonQuery();
    }

    public static bool ProbarConexion(out string error)
    {
        try
        {
            using var conexion = AbrirConexion();
            AsegurarEsquema();
            error = "";
            return true;
        }
        catch (Exception ex)
        {
            error = TraducirError(ex);
            return false;
        }
    }

    /// <summary>Convierte los errores de MySQL en mensajes entendibles para el usuario.</summary>
    public static string TraducirError(Exception ex)
    {
        if (ex is MySqlException mex)
        {
            return (int)mex.ErrorCode switch
            {
                1042 => "No se pudo conectar con MySQL. Verifica que el servicio MySQL este iniciado en el panel de XAMPP.",
                1045 => "Usuario o clave de MySQL incorrectos. Revisa la cadena de conexion (conexion.txt).",
                1049 => "La base 'taller_mecanico' no existe. Importa el script sql/taller_mecanico.sql desde phpMyAdmin.",
                1146 => "Falta una tabla en la base. Volve a importar el script sql/taller_mecanico.sql.",
                1451 => "No se puede eliminar porque tiene registros relacionados (por ejemplo, ordenes de trabajo).",
                1452 => "El dato relacionado seleccionado ya no existe. Actualiza la pantalla e intenta de nuevo.",
                1062 => "Ya existe un registro con ese valor.",
                1406 => "Uno de los textos es demasiado largo para el campo.",
                _ => $"Error de base de datos ({(int)mex.ErrorCode}): {mex.Message}"
            };
        }
        return ex.Message;
    }

    private static MySqlCommand CrearComando(MySqlTransaction tx, string sql, MySqlParameter[] parametros)
    {
        var comando = CrearComando(tx.Connection!, sql, parametros);
        comando.Transaction = tx;
        return comando;
    }

    private static MySqlCommand CrearComando(MySqlConnection conexion, string sql, MySqlParameter[] parametros)
    {
        var comando = new MySqlCommand(sql, conexion);
        if (parametros.Length > 0) comando.Parameters.AddRange(parametros);
        return comando;
    }
}
