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

public sealed record EmpresaComercial(string Nombre, string Ruta)
{
    /// <summary>La base SQL de la empresa es la última carpeta de la ruta (C:\Compac\Empresas\adMetalesAlfa → adMetalesAlfa).</summary>
    public string Base => BaseDe(Ruta);
    public static string BaseDe(string? ruta) =>
        string.IsNullOrWhiteSpace(ruta) ? "" : ruta.TrimEnd('\\', '/').Split('\\', '/').Last();
    public override string ToString() => $"{Nombre}  ·  {Base}";
    /// <summary>La empresa predeterminada de Comercial nunca se usa (dañaría la base default).</summary>
    public static bool EsPredeterminada(string? nombre) =>
        !string.IsNullOrWhiteSpace(nombre) && nombre.Trim().Contains("predeterminada", StringComparison.OrdinalIgnoreCase);
}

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

    /// <summary>Prueba SQL y regresa las empresas de Comercial (CompacWAdmin.dbo.Empresas, como la v3).</summary>
    public async Task<IReadOnlyList<EmpresaComercial>> ProbarAsync(ConfiguracionCaja cfg, string? contrasena)
    {
        var f = Fabrica(Completar(cfg), contrasena);
        await using var cn = new SqlConnection(f.Cadena("CompacWAdmin"));
        try { await cn.OpenAsync(); }
        catch (SqlException ex) { throw new InvalidOperationException($"No se pudo conectar a {cfg.Servidor} (CompacWAdmin): {ex.Message}", ex); }
        var empresas = (await cn.QueryAsync<(string Nombre, string Ruta)>(
                "SELECT CNOMBREEMPRESA, CRUTADATOS FROM dbo.Empresas WHERE CIDEMPRESA > 1 ORDER BY CNOMBREEMPRESA;"))
            .Select(e => new EmpresaComercial(e.Nombre.Trim(), e.Ruta.Trim()))
            .Where(e => !EmpresaComercial.EsPredeterminada(e.Nombre) && !EmpresaComercial.EsPredeterminada(e.Base)).ToList();
        if (empresas.Count == 0) throw new InvalidOperationException("SQL responde, pero CompacWAdmin no tiene empresas de Comercial.");
        return empresas;
    }

    /// <summary>
    /// La empresa predeterminada de Comercial (CIDEMPRESA = 1) nunca se usa: abrirla o escribir en ella daña la base default.
    /// Se revisa por id en CompacWAdmin y, además, por nombre de la base.
    /// </summary>
    private static async Task AsegurarNoPredeterminadaAsync(FabricaConexiones f, string ruta, string baseComercial)
    {
        if (EmpresaComercial.EsPredeterminada(baseComercial) || EmpresaComercial.EsPredeterminada(EmpresaComercial.BaseDe(ruta)))
            throw new InvalidOperationException("La empresa predeterminada de Comercial no se puede usar. Elige la empresa real.");
        await using var cn = new SqlConnection(f.Cadena("CompacWAdmin"));
        var id = await cn.ExecuteScalarAsync<int?>(
            "SELECT TOP 1 CIDEMPRESA FROM dbo.Empresas WHERE RTRIM(CRUTADATOS) = @ruta;", new { ruta = ruta.Trim() });
        if (id is null) throw new InvalidOperationException($"La ruta «{ruta}» no es de ninguna empresa de Comercial.");
        if (id <= 1) throw new InvalidOperationException("La empresa predeterminada de Comercial no se puede usar. Elige la empresa real.");
    }

    private ConfiguracionCaja Completar(ConfiguracionCaja cfg)
    {
        if (cfg.ContrasenaCifrada.Length > 0 || !Almacen.Existe) return cfg;
        var previa = LeerConfiguracion(out _);
        return previa is null ? cfg : cfg with { ContrasenaCifrada = previa.ContrasenaCifrada };
    }

    /// <summary>Guarda la configuración y crea/actualiza la base del POS. Las credenciales elevadas no se guardan.</summary>
    public async Task<ResultadoMigracion> GuardarYPrepararAsync(ConfiguracionCaja cfg, string? contrasena, string? usuarioElevado, string? contrasenaElevada)
    {
        if (contrasena is null) cfg = Completar(cfg);
        // La base de Comercial también debe abrir con este usuario.
        var f = Fabrica(cfg, contrasena);
        await AsegurarNoPredeterminadaAsync(f, cfg.RutaEmpresaComercial, cfg.BaseComercial);
        await using (var com = f.Comercial())
        {
            try { await com.OpenAsync(); }
            catch (SqlException ex) { throw new InvalidOperationException($"No se pudo abrir la base de Comercial «{cfg.BaseComercial}»: {ex.Message}", ex); }
        }
        var guardada = Almacen.Guardar(cfg, contrasena);
        Usar(guardada);
        return await PrepararBaseAsync(usuarioElevado, contrasenaElevada);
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
        await AsegurarNoPredeterminadaAsync(f, f.Configuracion.RutaEmpresaComercial, f.Configuracion.BaseComercial);
        try { await Sdk.IniciarSesionAsync(usuario, contrasena, f.Configuracion.RutaEmpresaComercial); }
        catch (ErrorSdkException ex) when (ex.Funcion == "fSetNombrePAQ")
        { throw new InvalidOperationException($"Comercial rechazó el usuario o la contraseña: {ex.MensajeSdk} (código {ex.Codigo}).", ex); }
        catch (ErrorSdkException ex) when (ex.Funcion == "fAbreEmpresa")
        { throw new InvalidOperationException($"El usuario es válido, pero no se pudo abrir la empresa «{f.Configuracion.RutaEmpresaComercial}»: {ex.MensajeSdk} (código {ex.Codigo}). Revisa la configuración de la caja.", ex); }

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
