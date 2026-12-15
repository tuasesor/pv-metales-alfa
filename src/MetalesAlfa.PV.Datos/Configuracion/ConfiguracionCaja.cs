using System.Runtime.Versioning;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.SqlClient;

namespace MetalesAlfa.PV.Datos.Configuracion;

/// <summary>
/// Lo único que vive en cada máquina: cómo conectarse. Todo lo demás está en la base (decisión E3 / secc. 15).
/// La contraseña se guarda cifrada con DPAPI de la máquina: si se copia el archivo a otra caja no sirve y pide configurar.
/// </summary>
public sealed record ConfiguracionCaja
{
    public string Servidor { get; init; } = @"localhost\COMPAC";
    public string Usuario { get; init; } = "";
    public string ContrasenaCifrada { get; init; } = "";
    public bool SeguridadIntegrada { get; init; }
    public string BasePV { get; init; } = "PV_MetalesAlfa";
    public string BaseComercial { get; init; } = "adMetalesAlfa";
    /// <summary>Ruta de la empresa para fAbreEmpresa (CompacWAdmin.Empresas.CRUTADATOS).</summary>
    public string RutaEmpresaComercial { get; init; } = "";
    public string Caja { get; init; } = "CAJA-01";
    public bool CifrarConexion { get; init; }
    /// <summary>Copia local del hash de la clave de soporte (sirve aunque la base no conecte). Se sincroniza con pv_Configuracion.</summary>
    public string ClaveSoporteHash { get; init; } = ClaveSoporte.HashPorOmision;
}

public interface IProtectorSecretos
{
    string Proteger(string texto);
    string Desproteger(string protegido);
}

/// <summary>DPAPI con alcance de máquina: solo esa PC puede descifrar.</summary>
[SupportedOSPlatform("windows")]
public sealed class ProtectorDpapi : IProtectorSecretos
{
    private static readonly byte[] Entropia = Encoding.UTF8.GetBytes("DelAngel.PVMetalesAlfa.v4");

    public string Proteger(string texto) =>
        Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(texto), Entropia, DataProtectionScope.LocalMachine));

    public string Desproteger(string protegido) =>
        Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(protegido), Entropia, DataProtectionScope.LocalMachine));
}

public sealed class ConfiguracionInvalidaException(string mensaje, Exception? interna = null) : Exception(mensaje, interna);

public sealed class AlmacenConfiguracion(IProtectorSecretos protector, string? ruta = null)
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public string Ruta { get; } = ruta ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "DelAngel", "PVMetalesAlfa", "caja.json");

    public bool Existe => File.Exists(Ruta);

    public ConfiguracionCaja? Leer()
    {
        if (!Existe) return null;
        var cfg = JsonSerializer.Deserialize<ConfiguracionCaja>(File.ReadAllText(Ruta), Json);
        if (cfg is null) return null;
        // Comprueba que esta máquina puede descifrar; si no (archivo copiado de otra caja), hay que configurar.
        if (!cfg.SeguridadIntegrada && cfg.ContrasenaCifrada.Length > 0)
        {
            try { _ = protector.Desproteger(cfg.ContrasenaCifrada); }
            catch (Exception ex) when (ex is CryptographicException or FormatException)
            {
                throw new ConfiguracionInvalidaException("La configuración es de otra computadora. Vuelve a configurar la conexión.", ex);
            }
        }
        return cfg;
    }

    public ConfiguracionCaja Guardar(ConfiguracionCaja cfg, string? contrasenaEnClaro)
    {
        if (contrasenaEnClaro is not null)
            cfg = cfg with { ContrasenaCifrada = contrasenaEnClaro.Length == 0 ? "" : protector.Proteger(contrasenaEnClaro) };
        Directory.CreateDirectory(Path.GetDirectoryName(Ruta)!);
        File.WriteAllText(Ruta, JsonSerializer.Serialize(cfg, Json));
        return cfg;
    }
}

/// <summary>Cadenas de conexión. La contraseña solo existe descifrada dentro del builder.</summary>
public sealed class FabricaConexiones(ConfiguracionCaja cfg, IProtectorSecretos protector)
{
    public ConfiguracionCaja Configuracion => cfg;

    public SqlConnection PV() => new(Cadena(cfg.BasePV));
    public SqlConnection Comercial() => new(Cadena(cfg.BaseComercial));
    public SqlConnection Maestra() => new(Cadena("master"));

    public string Cadena(string baseDatos, string? usuario = null, string? contrasena = null)
    {
        var b = new SqlConnectionStringBuilder
        {
            DataSource = cfg.Servidor,
            InitialCatalog = baseDatos,
            ApplicationName = $"PV Metales Alfa v4 ({cfg.Caja})",
            TrustServerCertificate = true,
            Encrypt = cfg.CifrarConexion,
            ConnectTimeout = 10
        };
        if (usuario is not null)
        {
            b.UserID = usuario;
            b.Password = contrasena ?? "";
        }
        else if (cfg.SeguridadIntegrada) b.IntegratedSecurity = true;
        else
        {
            b.UserID = cfg.Usuario;
            b.Password = cfg.ContrasenaCifrada.Length == 0 ? "" : protector.Desproteger(cfg.ContrasenaCifrada);
        }
        return b.ConnectionString;
    }
}
