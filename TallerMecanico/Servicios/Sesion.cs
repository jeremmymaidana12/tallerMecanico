namespace TallerMecanico.Servicios;

/// <summary>Datos del usuario (empleado) que inicio sesion.</summary>
public sealed record UsuarioSesion(
    int Id, string Nombre, string Correo, int IdTipo, string Rol,
    int IdEmpresa, string Empresa, int IdSucursal, string Sucursal,
    bool EsAdminSistema, IReadOnlySet<string> Modulos)
{
    /// <summary>Administrador de su empresa: ve la seccion Administracion (sucursales, usuarios, roles).</summary>
    public bool EsAdmin => EsAdminSistema ||
        string.Equals(Rol, Sesion.RolAdministrador, StringComparison.OrdinalIgnoreCase);

    /// <summary>Iniciales para el avatar del menu. Ej.: "María González" = "MG".</summary>
    public string Iniciales => string.Concat(Nombre
        .Split(' ', StringSplitOptions.RemoveEmptyEntries)
        .Take(2)
        .Select(p => char.ToUpperInvariant(p[0])));
}

/// <summary>Usuario conectado en este momento. Todos los formularios lo consultan desde aca.</summary>
public static class Sesion
{
    /// <summary>Texto de tipos_empleados.descripcion que tiene permisos de administrador.</summary>
    public const string RolAdministrador = "Administrador";

    public static UsuarioSesion? Actual { get; private set; }

    public static bool EsAdmin => Actual?.EsAdmin == true;

    /// <summary>Solo el administrador del sistema da de alta empresas y habilita sus modulos.</summary>
    public static bool EsAdminSistema => Actual?.EsAdminSistema == true;

    /// <summary>Empresa del usuario conectado (0 si no hay sesion). Todos los datos se filtran por esta.</summary>
    public static int IdEmpresa => Actual?.IdEmpresa ?? 0;

    /// <summary>True si la empresa del usuario tiene habilitado el modulo (ver la clase Modulos).</summary>
    public static bool TieneModulo(string codigo) => Actual?.Modulos.Contains(codigo) == true;

    /// <summary>Lanza un error si la empresa no tiene el modulo habilitado.</summary>
    public static void ExigirModulo(string codigo)
    {
        if (Actual is not null && !TieneModulo(codigo))
            throw new InvalidOperationException("Tu empresa no tiene habilitado este módulo. Consultá con el administrador del sistema.");
    }

    public static void Iniciar(UsuarioSesion usuario) => Actual = usuario;

    public static void Cerrar() => Actual = null;
}
