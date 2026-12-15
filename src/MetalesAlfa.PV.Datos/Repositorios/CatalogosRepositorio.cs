using Dapper;
using MetalesAlfa.PV.Dominio.Comun;
using MetalesAlfa.PV.Dominio.Documentos;
using MetalesAlfa.PV.Dominio.Impuestos;
using MetalesAlfa.PV.Dominio.Placas;
using MetalesAlfa.PV.Dominio.Seguridad;
using Microsoft.Data.SqlClient;
using System.Globalization;

namespace MetalesAlfa.PV.Datos.Repositorios;

public sealed record ConceptoComercial(TipoDocumento TipoDocumento, bool Credito, string CodigoConcepto, string Serie, string Nombre);

public sealed record CalibreConMaterial(Material Material, Calibre Calibre);

public sealed class CatalogosRepositorio(Func<SqlConnection> conexionPV)
{
    public async Task<IReadOnlyDictionary<string, string>> ConfiguracionAsync()
    {
        await using var cn = conexionPV();
        return (await cn.QueryAsync<(string Clave, string Valor)>("SELECT Clave, Valor FROM dbo.pv_Configuracion;"))
            .ToDictionary(x => x.Clave, x => x.Valor, StringComparer.OrdinalIgnoreCase);
    }

    public async Task<string?> ValorAsync(string clave)
    {
        await using var cn = conexionPV();
        return await cn.ExecuteScalarAsync<string?>("SELECT Valor FROM dbo.pv_Configuracion WHERE Clave = @clave;", new { clave });
    }

    public async Task GuardarValorAsync(string clave, string valor, string? descripcion = null)
    {
        await using var cn = conexionPV();
        await cn.ExecuteAsync("""
            MERGE dbo.pv_Configuracion AS t
            USING (SELECT @clave AS Clave) AS s ON t.Clave = s.Clave
            WHEN MATCHED THEN UPDATE SET Valor = @valor
            WHEN NOT MATCHED THEN INSERT (Clave, Valor, Descripcion) VALUES (@clave, @valor, @descripcion);
            """, new { clave, valor, descripcion });
    }

    public async Task<ResolutorIva> ResolutorIvaAsync()
    {
        var c = await ConfiguracionAsync();
        var origen = Enum.TryParse<OrigenIva>(c.GetValueOrDefault("IVA.Origen"), true, out var o) ? o : OrigenIva.Fijo;
        var tasa = decimal.TryParse(c.GetValueOrDefault("IVA.TasaFija"), NumberStyles.Number, CultureInfo.InvariantCulture, out var t) ? t : 0.16m;
        return new ResolutorIva(origen, Porcentaje.DesdeFraccion(tasa));
    }

    public async Task<ConceptoComercial?> ConceptoAsync(TipoDocumento tipo, bool credito)
    {
        await using var cn = conexionPV();
        var r = await cn.QuerySingleOrDefaultAsync<(byte TipoDocumento, bool Credito, string CodigoConcepto, string Serie, string Nombre)?>(
            "SELECT TipoDocumento, Credito, CodigoConcepto, Serie, Nombre FROM dbo.pv_ConceptosComercial WHERE TipoDocumento = @t AND Credito = @credito;",
            new { t = (byte)tipo, credito });
        return r is { } x ? new ConceptoComercial((TipoDocumento)x.TipoDocumento, x.Credito, x.CodigoConcepto, x.Serie, x.Nombre) : null;
    }

    public async Task<IReadOnlyList<CalibreConMaterial>> CalibresAsync()
    {
        await using var cn = conexionPV();
        var filas = await cn.QueryAsync<(string Clave, string Nombre, decimal Factor, decimal Merma, int Dieciseisavos, string Texto,
            string CodigoProducto, string CodigoServicio, decimal MedidaMinimaCorte, bool SePuedePartir)>("""
            SELECT m.Clave, m.Nombre, m.FactorKgM2Por16, m.Merma, c.Dieciseisavos, c.Texto, c.CodigoProducto, c.CodigoServicio,
                   c.MedidaMinimaCorte, c.SePuedePartir
            FROM dbo.pv_Calibres c JOIN dbo.pv_Materiales m ON m.IdMaterial = c.IdMaterial
            WHERE c.Activo = 1 AND m.Activo = 1 ORDER BY m.Clave, c.Dieciseisavos;
            """);
        return filas.Select(f => new CalibreConMaterial(
            new Material(f.Clave, f.Nombre, f.Factor, Porcentaje.DesdeFraccion(f.Merma)),
            new Calibre(f.Dieciseisavos, f.Texto, f.CodigoProducto, f.CodigoServicio, f.MedidaMinimaCorte, f.SePuedePartir))).ToList();
    }

    /// <summary>Códigos de producto que se pueden partir al dividir remisiones.</summary>
    public async Task<ISet<string>> CodigosDivisiblesAsync()
    {
        await using var cn = conexionPV();
        return (await cn.QueryAsync<string>("SELECT CodigoProducto FROM dbo.pv_Calibres WHERE Activo = 1 AND SePuedePartir = 1;"))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    /// <summary>Alta, cambio o (des)activación de un calibre desde el catálogo (solo Administrador).</summary>
    public async Task GuardarCalibreAsync(string claveMaterial, Calibre calibre, bool activo, UsuarioPV usuario)
    {
        PoliticaPermisos.Exigir(usuario, Accion.Configurar);
        await using var cn = conexionPV();
        await cn.ExecuteAsync("""
            DECLARE @idMat int = (SELECT IdMaterial FROM dbo.pv_Materiales WHERE Clave = @claveMaterial);
            IF @idMat IS NULL THROW 50001, 'No existe el material.', 1;
            MERGE dbo.pv_Calibres AS t
            USING (SELECT @idMat AS IdMaterial, @Dieciseisavos AS Dieciseisavos) AS s
            ON t.IdMaterial = s.IdMaterial AND t.Dieciseisavos = s.Dieciseisavos
            WHEN MATCHED THEN UPDATE SET Texto = @Texto, CodigoProducto = @prod, CodigoServicio = @serv,
                MedidaMinimaCorte = @MedidaMinimaCorte, SePuedePartir = @SePuedePartir, Activo = @activo
            WHEN NOT MATCHED THEN INSERT (IdMaterial, Dieciseisavos, Texto, CodigoProducto, CodigoServicio, MedidaMinimaCorte, SePuedePartir, Activo)
                VALUES (@idMat, @Dieciseisavos, @Texto, @prod, @serv, @MedidaMinimaCorte, @SePuedePartir, @activo);
            """, new
        {
            claveMaterial = claveMaterial.Trim().ToUpperInvariant(), calibre.Dieciseisavos, calibre.Texto,
            prod = calibre.CodigoProducto.Trim().ToUpperInvariant(), serv = calibre.CodigoServicio.Trim().ToUpperInvariant(),
            calibre.MedidaMinimaCorte, calibre.SePuedePartir, activo
        });
    }

    public async Task GuardarFactorMaterialAsync(string clave, decimal factor, UsuarioPV usuario)
    {
        PoliticaPermisos.Exigir(usuario, Accion.Configurar);
        if (factor <= 0m) throw new ReglaNegocioException("El factor debe ser mayor a cero.");
        await using var cn = conexionPV();
        await cn.ExecuteAsync("UPDATE dbo.pv_Materiales SET FactorKgM2Por16 = @factor WHERE Clave = @clave;", new { clave = clave.ToUpperInvariant(), factor });
    }

    /// <summary>Rol y agente del usuario de Comercial. SUPERVISOR siempre es Administrador.</summary>
    public async Task<UsuarioPV> UsuarioAsync(int idUsuarioComercial, string nombreUsuario)
    {
        await using var cn = conexionPV();
        var r = await cn.QuerySingleOrDefaultAsync<(byte Rol, string? CodigoAgente)?>(
            "SELECT Rol, CodigoAgente FROM dbo.pv_Usuarios WHERE IdUsuarioComercial = @idUsuarioComercial AND Activo = 1;",
            new { idUsuarioComercial });
        var rol = UsuarioPV.RolPorOmision(nombreUsuario, r is { } x ? (Rol)x.Rol : null);
        return new UsuarioPV(idUsuarioComercial, nombreUsuario.Trim().ToUpperInvariant(), rol, r?.CodigoAgente ?? "");
    }
}
