using System.ComponentModel;
using System.Data;
using TallerMecanico.Datos;
using TallerMecanico.Modelos;
using TallerMecanico.Servicios;
using TallerMecanico.UI;

namespace TallerMecanico.Formularios;

/// <summary>
/// ABM de empresas (solo el administrador del sistema).
/// Al dar de alta una empresa se eligen sus modulos habilitados y se crea su primer usuario
/// administrador; la sucursal "Casa Central" se crea automaticamente.
/// </summary>
[DesignerCategory("Code")]
public class FrmEmpresas : FrmAbmBase
{
    private readonly EmpresaService _servicio = new();
    private readonly ModuloService _modulos = new();

    private readonly TextBox txtNombre = new() { MaxLength = 150 };
    private readonly TextBox txtRuc = new() { MaxLength = 30 };
    private readonly TextBox txtDireccion = new() { MaxLength = 255 };
    private readonly TextBox txtCorreo = new() { MaxLength = 120 };
    private readonly TextBox txtRubro = new() { MaxLength = 100 };
    private readonly TextBox txtImagen = new() { MaxLength = 500 };
    private readonly CheckBox chkActiva = new() { Text = "Activa (sus usuarios pueden ingresar)", Checked = true, Height = 26 };
    private readonly CheckedListBox clbModulos = new() { CheckOnClick = true, IntegralHeight = false };

    // Primer usuario de la empresa: solo se pide en el alta.
    private readonly TextBox txtAdminNombre = new() { MaxLength = 150 };
    private readonly TextBox txtAdminCorreo = new() { MaxLength = 120 };
    private readonly TextBox txtAdminClave = new() { MaxLength = 100, UseSystemPasswordChar = true };
    private readonly List<Control> _camposAdmin = [];

    /// <summary>Elemento de la lista de modulos.</summary>
    private sealed record ItemModulo(int Id, string Nombre)
    {
        public override string ToString() => Nombre;
    }

    public FrmEmpresas()
    {
        Titulo = "Empresas";
        Subtitulo = "Empresas que usan el sistema y los módulos que tiene habilitados cada una.";
        NombreEntidad = "empresa";
        NombreEntidadPlural = "empresas";
        TextoAlta = "Nueva empresa";
        TextoEdicion = "Editar empresa";

        AgregarCampo("Nombre / Razón social", txtNombre, obligatorio: true);
        AgregarCampo("RUC", txtRuc);
        AgregarCampo("Dirección", txtDireccion, ayuda: "También se usa para la Casa Central.");
        AgregarCampo("Correo", txtCorreo);
        AgregarCampo("Rubro", txtRubro);
        AgregarCampo("URL del logo", txtImagen);
        AgregarCampo("Estado", chkActiva);
        AgregarCampo("Módulos habilitados", clbModulos, alto: Lienzo.Px(170),
            ayuda: "Tildá los módulos que puede usar la empresa.");

        int desde = pnlCampos.Controls.Count;
        AgregarCampo("Administrador de la empresa", txtAdminNombre, obligatorio: true,
            ayuda: "Primer usuario: después crea los demás desde Usuarios.");
        AgregarCampo("Correo del administrador", txtAdminCorreo, obligatorio: true, ayuda: "Es su usuario para ingresar.");
        AgregarCampo("Clave del administrador", txtAdminClave, obligatorio: true, ayuda: "Al menos 6 caracteres.");
        _camposAdmin.AddRange(pnlCampos.Controls.Cast<Control>().Skip(desde));
    }

    protected override DataTable ObtenerDatos() => Db.ConsultarTabla(@"
        SELECT e.id,
               e.nombre                    AS `Empresa`,
               COALESCE(e.ruc, '')         AS `RUC`,
               COALESCE(e.rubro, '')       AS `Rubro`,
               IF(e.activa = 1, 'Activa', 'Inactiva') AS `Estado`,
               (SELECT COUNT(*) FROM sucursales s WHERE s.id_empresa = e.id) AS `Sucursales`,
               (SELECT COUNT(*) FROM empleados em WHERE em.id_empresa = e.id) AS `Usuarios`,
               COALESCE((SELECT GROUP_CONCAT(m.nombre ORDER BY m.orden SEPARATOR ', ')
                           FROM empresa_modulos em
                           JOIN modulos m ON m.id = em.id_modulo
                          WHERE em.id_empresa = e.id AND em.habilitado = 1), '(ninguno)') AS `Módulos`
          FROM empresas e
      ORDER BY e.nombre");

    protected override void LimpiarCampos()
    {
        foreach (var t in new[] { txtNombre, txtRuc, txtDireccion, txtCorreo, txtRubro, txtImagen,
                                  txtAdminNombre, txtAdminCorreo, txtAdminClave })
            t.Clear();
        chkActiva.Checked = true;
        CargarModulos(null);
        MostrarCamposAdmin(true); // si es edicion, CargarRegistro los oculta
    }

    protected override void CargarRegistro(object id)
    {
        var e = _servicio.Obtener(Convert.ToInt64(id))
                ?? throw new InvalidOperationException("La empresa ya no existe. Actualizá la pantalla.");
        txtNombre.Text = e.Nombre;
        txtRuc.Text = e.Ruc ?? "";
        txtDireccion.Text = e.Direccion ?? "";
        txtCorreo.Text = e.Correo ?? "";
        txtRubro.Text = e.Rubro ?? "";
        txtImagen.Text = e.ImgUrl ?? "";
        chkActiva.Checked = e.Activa;
        CargarModulos(e.Id);
        MostrarCamposAdmin(false);
    }

    /// <summary>Lista de modulos tildados segun la empresa (null = empresa nueva, todos tildados).</summary>
    private void CargarModulos(long? idEmpresa)
    {
        clbModulos.Items.Clear();
        foreach (DataRow f in _modulos.ListarConEstado(idEmpresa).Rows)
        {
            var item = new ItemModulo(Convert.ToInt32(f["id"]), Convert.ToString(f["nombre"]) ?? "");
            clbModulos.Items.Add(item, Convert.ToInt32(f["habilitado"]) == 1);
        }
    }

    private void MostrarCamposAdmin(bool visible)
    {
        foreach (var c in _camposAdmin) c.Visible = visible;
    }

    private List<int> ModulosTildados() => clbModulos.CheckedItems.Cast<ItemModulo>().Select(m => m.Id).ToList();

    protected override bool ValidarCampos()
    {
        var nombre = txtNombre.Text.Trim();
        if (nombre.Length == 0) return MarcarError(txtNombre, "Ingresá el nombre de la empresa.");
        var correo = txtCorreo.Text.Trim();
        if (correo.Length > 0 && !CorreoValido(correo))
            return MarcarError(txtCorreo, "El correo no parece válido.");

        var ruc = txtRuc.Text.Trim();
        if (ruc.Length > 0)
        {
            var repetidos = Db.Escalar("SELECT COUNT(*) FROM empresas WHERE ruc = @ruc AND (@id IS NULL OR id <> @id)",
                Db.P("@ruc", ruc), Db.P("@id", IdActual));
            if (Convert.ToInt32(repetidos) > 0)
                return MarcarError(txtRuc, "Ya hay una empresa con ese RUC.");
        }

        if (IdActual is not null && Convert.ToInt32(IdActual) == Sesion.IdEmpresa && !chkActiva.Checked)
            return MarcarError(chkActiva, "No podés desactivar la empresa con la que ingresaste.");
        if (ModulosTildados().Count == 0)
            return MarcarError(clbModulos, "Tildá al menos un módulo.");

        if (IdActual is null)
        {
            if (txtAdminNombre.Text.Trim().Length == 0)
                return MarcarError(txtAdminNombre, "Ingresá el nombre del administrador de la empresa.");
            var correoAdmin = txtAdminCorreo.Text.Trim();
            if (!CorreoValido(correoAdmin))
                return MarcarError(txtAdminCorreo, "Ingresá un correo válido para el administrador.");
            var usado = Db.Escalar("SELECT COUNT(*) FROM empleados WHERE correo = @c", Db.P("@c", correoAdmin));
            if (Convert.ToInt32(usado) > 0)
                return MarcarError(txtAdminCorreo, "Ya hay un usuario con ese correo.");
            if (txtAdminClave.Text.Length < 6)
                return MarcarError(txtAdminClave, "La clave debe tener al menos 6 caracteres.");
        }
        return true;
    }

    private static bool CorreoValido(string correo) => correo.Contains('@') && correo.Contains('.');

    protected override object? Guardar(object? id)
    {
        var empresa = new Empresa
        {
            Id = id is null ? 0 : Convert.ToInt64(id),
            Nombre = txtNombre.Text.Trim(),
            Ruc = Texto.ONulo(txtRuc.Text),
            Direccion = Texto.ONulo(txtDireccion.Text),
            Correo = Texto.ONulo(txtCorreo.Text),
            Rubro = Texto.ONulo(txtRubro.Text),
            ImgUrl = Texto.ONulo(txtImagen.Text),
            Activa = chkActiva.Checked
        };

        if (id is not null)
        {
            _servicio.Modificar(empresa, ModulosTildados());
            return id;
        }

        var administrador = new Empleado
        {
            Nombre = txtAdminNombre.Text.Trim(),
            Correo = txtAdminCorreo.Text.Trim(),
            PasswordHash = Seguridad.HashClave(txtAdminClave.Text)
        };
        return (int)_servicio.Alta(empresa, ModulosTildados(), administrador);
    }

    protected override void Eliminar(object id) => _servicio.Eliminar(Convert.ToInt64(id));

    protected override void AjustarColumnas(DataGridView grilla)
    {
        if (grilla.Columns["Empresa"] is { } e) { e.FillWeight = 160; e.DefaultCellStyle.Font = Tema.FuenteNegrita; }
        if (grilla.Columns["Módulos"] is { } m) m.FillWeight = 220;
        foreach (var nombre in new[] { "Sucursales", "Usuarios" })
            if (grilla.Columns[nombre] is { } c) c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleCenter;
    }
}
