using System.Security.Cryptography;
using MetalesAlfa.PV.Datos.Configuracion;
using Microsoft.Data.SqlClient;

namespace MetalesAlfa.PV.Integracion.Pruebas;

public class ConfiguracionPruebas
{
    private sealed class ProtectorFalso(bool fallar = false) : IProtectorSecretos
    {
        public string Proteger(string t) => "X" + new string(t.Reverse().ToArray());
        public string Desproteger(string p) => fallar ? throw new CryptographicException("otra máquina") : new string(p[1..].Reverse().ToArray());
    }

    [Fact]
    public void Guarda_cifrado_y_arma_la_cadena()
    {
        var ruta = Path.Combine(Path.GetTempPath(), $"caja_{Guid.NewGuid():N}.json");
        try
        {
            var almacen = new AlmacenConfiguracion(new ProtectorFalso(), ruta);
            almacen.Guardar(new ConfiguracionCaja { Servidor = @"SRV\COMPAC", Usuario = "pv_metalesalfa", Caja = "CAJA-03" }, "S3creta!");
            Assert.DoesNotContain("S3creta!", File.ReadAllText(ruta));
            var cfg = almacen.Leer()!;
            var b = new SqlConnectionStringBuilder(new FabricaConexiones(cfg, new ProtectorFalso()).Cadena("PV_MetalesAlfa"));
            Assert.Equal(("pv_metalesalfa", "S3creta!", "PV_MetalesAlfa"), (b.UserID, b.Password, b.InitialCatalog));
            Assert.Contains("CAJA-03", b.ApplicationName);
        }
        finally { File.Delete(ruta); }
    }

    [Fact]
    public void Archivo_copiado_de_otra_caja_pide_configurar()
    {
        var ruta = Path.Combine(Path.GetTempPath(), $"caja_{Guid.NewGuid():N}.json");
        try
        {
            new AlmacenConfiguracion(new ProtectorFalso(), ruta).Guardar(new ConfiguracionCaja { Usuario = "u" }, "x");
            Assert.Throws<ConfiguracionInvalidaException>(() => new AlmacenConfiguracion(new ProtectorFalso(fallar: true), ruta).Leer());
        }
        finally { File.Delete(ruta); }
    }
}
