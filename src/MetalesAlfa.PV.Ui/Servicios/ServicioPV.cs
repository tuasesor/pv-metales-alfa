using System.Runtime.Versioning;
using Dapper;
using MetalesAlfa.PV.Comercial;
using MetalesAlfa.PV.Datos.Comercial;
using MetalesAlfa.PV.Datos.Configuracion;
using MetalesAlfa.PV.Datos.Migraciones;
using MetalesAlfa.PV.Datos.Repositorios;
using MetalesAlfa.PV.Dominio.Puertos;
using MetalesAlfa.PV.Dominio.Seguridad;
using Microsoft.Data.SqlClient;

namespace MetalesAlfa.PV.Ui.Servicios;

/// <summary>Une configuración de la caja, base del POS, consultas a Comercial y SDK. Solo Windows (DPAPI y SDK x86).</summary>
[SupportedOSPlatform("windows")]
public sealed class ServicioPV : IDisposable
{
    private readonly IProtectorSecretos _protector = new ProtectorDpapi();
    private SdkComercial? _sdk;

    public ServicioPV() => Almacen = new AlmacenConfiguracion(_protector);

    public AlmacenConfiguracion Almacen { get; }
    public FabricaConexiones? Conexiones { get; private set; }
    public IConsultaComercial? Comercial { get; private set; }
    public ISdkComercial Sdk => _sdk ??= new SdkComercial();

    /// <summary>Lee la configuración de esta máquina; null si hay que configurarla (primera vez u otra PC).</summary>
    public ConfiguracionCaja? LeerConfiguracion(out string? motivo)
    {
        motivo = null;
        try { return Almacen.Leer(); }
        catch (ConfiguracionInvalidaException ex) { motivo = ex.Message; return null; }
    }

    public void Usar(ConfiguracionCaja cfg)
    {
        Conexiones = new FabricaConexiones(cfg, _protector);
        Comercial = new ConsultaComercialSql(Conexiones.Comercial);
    }

    /// <summary>Prueba SQL (master) y la base de la empresa con la contraseña capturada o la guardada.</summary>
    public async Task ProbarAsync(ConfiguracionCaja cfg, string? contrasena)
    {
        var f = Fabrica(cfg, contrasena);
        await using (var cn = f.Maestra()) await cn.OpenAsync();
        await using var com = f.Comercial();
        try { await com.OpenAsync(); }
        catch (SqlException ex) { throw new InvalidOperationException($"SQL responde, pero no se pudo abrir la base de Comercial «{cfg.BaseComercial}»: {ex.Message}", ex); }
    }

    /// <summary>Guarda la configuración y crea/actualiza la base del POS. Las credenciales elevadas no se guardan.</summary>
    public async Task GuardarYPrepararAsync(ConfiguracionCaja cfg, string? contrasena, string? usuarioElevado, string? contrasenaElevada)
    {
        var previa = Almacen.Existe ? LeerConfiguracion(out _) : null;
        if (contrasena is null && previa is not null) cfg = cfg with { ContrasenaCifrada = previa.ContrasenaCifrada };
        await ProbarAsync(cfg, contrasena);
        var guardada = Almacen.Guardar(cfg, contrasena);
        Usar(guardada);
        await PrepararBaseAsync(usuarioElevado, contrasenaElevada);
    }

    public async Task<ResultadoMigracion> PrepararBaseAsync(string? usuarioElevado = null, string? contrasenaElevada = null)
    {
        var f = Conexiones ?? throw new InvalidOperationException("Falta la configuración de la caja.");
        var cfg = f.Configuracion;
        var elevada = string.IsNullOrWhiteSpace(usuarioElevado) ? null : f.Cadena("master", usuarioElevado, contrasenaElevada);
        return await new MigradorBase(f.Cadena("master"), f.Cadena(cfg.BasePV), cfg.BasePV, cfg.Caja).AsegurarAsync(elevada);
    }

    public async Task<IReadOnlyList<string>> CajasAsync()
    {
        await using var cn = Conexiones!.PV();
        return (await cn.QueryAsync<string>("SELECT Clave FROM dbo.pv_Cajas WHERE Activa = 1 ORDER BY Clave;")).ToList();
    }

    /// <summary>
    /// Como la v3: valida usuario y contraseña con el SDK y luego busca el usuario en RepositorioAdminPAQ.dbo.CAC10000.
    /// El rol y el agente salen de pv_Usuarios (SUPERVISOR = Administrador por omisión).
    /// </summary>
    public async Task<UsuarioPV> IniciarSesionAsync(string usuario, string contrasena, string caja)
    {
        var f = Conexiones!;
        try { await Sdk.IniciarSesionAsync(usuario, contrasena, f.Configuracion.RutaEmpresaComercial); }
        catch (ErrorSdkException ex) { throw new InvalidOperationException("Usuario o contraseña incorrectos según Comercial.", ex); }

        await using var cn = new SqlConnection(f.Cadena("RepositorioAdminPAQ"));
        var fila = (IDictionary<string, object>?)await cn.QueryFirstOrDefaultAsync(
            "SELECT TOP 1 * FROM dbo.CAC10000 WHERE CLAVE = @usuario;", new { usuario });
        if (fila is null) throw new InvalidOperationException($"El usuario {usuario} no existe en Comercial (CAC10000).");
        var id = IdDeUsuario(fila);
        var u = await new CatalogosRepositorio(f.PV).UsuarioAsync(id, usuario);
        if (f.Configuracion.Caja != caja) Almacen.Guardar(f.Configuracion with { Caja = caja }, null);
        return u;
    }

    /// <summary>La columna del id en CAC10000 se confirma en el servidor real; se aceptan los nombres habituales.</summary>
    internal static int IdDeUsuario(IDictionary<string, object> fila)
    {
        foreach (var nombre in new[] { "IDUSUARIO", "CIDUSUARIO", "ID", "IDUSER" })
        {
            var k = fila.Keys.FirstOrDefault(x => string.Equals(x, nombre, StringComparison.OrdinalIgnoreCase));
            if (k is not null && fila[k] is not null) return Convert.ToInt32(fila[k]);
        }
        throw new InvalidOperationException("No se encontró la columna del id de usuario en CAC10000.");
    }

    private FabricaConexiones Fabrica(ConfiguracionCaja cfg, string? contrasena) =>
        new(contrasena is null ? cfg : cfg with { ContrasenaCifrada = contrasena.Length == 0 ? "" : _protector.Proteger(contrasena) }, _protector);

    public void Dispose() => _sdk?.Dispose();
}
