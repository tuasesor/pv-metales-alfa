using System.Reflection;
using System.Text.RegularExpressions;
using Dapper;
using Microsoft.Data.SqlClient;

namespace MetalesAlfa.PV.Datos.Migraciones;

public sealed record Migracion(int Version, string Nombre, string Script);

public sealed record ResultadoMigracion(bool BaseCreada, int VersionAnterior, int VersionActual, IReadOnlyList<string> Aplicadas);

/// <summary>El usuario designado no puede crear la base: hay que pedir UNA vez credenciales con permiso (no se guardan).</summary>
public sealed class RequierePermisosException(string mensaje, Exception interna) : Exception(mensaje, interna);

/// <summary>
/// Crea PV_MetalesAlfa si no existe y aplica las migraciones pendientes al iniciar (secc. 19).
/// Usa un candado de aplicación para que dos cajas que arrancan juntas no migren al mismo tiempo.
/// </summary>
public sealed partial class MigradorBase(string cadenaMaestra, string cadenaPV, string nombreBase, string equipo)
{
    public static IReadOnlyList<Migracion> MigracionesIncluidas()
    {
        var asm = typeof(MigradorBase).Assembly;
        return asm.GetManifestResourceNames()
            .Select(n => (n, m: NombreRecurso().Match(n)))
            .Where(x => x.m.Success)
            .Select(x => new Migracion(int.Parse(x.m.Groups["v"].Value), x.m.Groups["nombre"].Value, Leer(asm, x.n)))
            .OrderBy(m => m.Version)
            .ToList();
    }

    public static int VersionMasReciente => MigracionesIncluidas().Max(m => m.Version);

    /// <summary>Divide un script en lotes por las líneas «GO».</summary>
    public static IReadOnlyList<string> DividirLotes(string script) =>
        SeparadorGo().Split(script).Select(l => l.Trim()).Where(l => l.Length > 0).ToList();

    public async Task<ResultadoMigracion> AsegurarAsync(string? cadenaMaestraElevada = null, CancellationToken ct = default)
    {
        var creada = await CrearSiNoExisteAsync(cadenaMaestraElevada ?? cadenaMaestra, ct);

        await using var cn = new SqlConnection(cadenaPV);
        await cn.OpenAsync(ct);
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync(ct);
        await cn.ExecuteAsync("EXEC sp_getapplock @Resource = N'PV_Migracion', @LockMode = N'Exclusive', @LockOwner = N'Transaction', @LockTimeout = 60000;", transaction: tx);
        // Dentro del candado: si dos cajas arrancan a la vez, solo una crea la tabla.
        await cn.ExecuteAsync("""
            IF OBJECT_ID(N'dbo.pv_VersionBase') IS NULL
            CREATE TABLE dbo.pv_VersionBase (
                Version int NOT NULL CONSTRAINT PK_pv_VersionBase PRIMARY KEY,
                Nombre  nvarchar(200) NOT NULL,
                Fecha   datetime2(0) NOT NULL CONSTRAINT DF_pv_VersionBase_Fecha DEFAULT SYSDATETIME(),
                Equipo  nvarchar(60) NOT NULL);
            """, transaction: tx);
        var anterior = await cn.ExecuteScalarAsync<int?>("SELECT MAX(Version) FROM dbo.pv_VersionBase;", transaction: tx) ?? 0;
        var aplicadas = new List<string>();
        foreach (var m in MigracionesIncluidas().Where(m => m.Version > anterior))
        {
            foreach (var lote in DividirLotes(m.Script))
                await new SqlCommand(lote, cn, tx) { CommandTimeout = 300 }.ExecuteNonQueryAsync(ct);
            await cn.ExecuteAsync("INSERT dbo.pv_VersionBase (Version, Nombre, Equipo) VALUES (@Version, @Nombre, @equipo);",
                new { m.Version, m.Nombre, equipo }, tx);
            aplicadas.Add($"{m.Version:0000} {m.Nombre}");
        }
        await tx.CommitAsync(ct);
        var actual = aplicadas.Count > 0 ? MigracionesIncluidas().Max(m => m.Version) : anterior;
        return new ResultadoMigracion(creada, anterior, actual, aplicadas);
    }

    private async Task<bool> CrearSiNoExisteAsync(string cadena, CancellationToken ct)
    {
        await using var cn = new SqlConnection(cadena);
        await cn.OpenAsync(ct);
        if (await cn.ExecuteScalarAsync<int?>("SELECT DB_ID(@nombreBase);", new { nombreBase }) is not null) return false;
        // Varias cajas pueden arrancar a la vez: solo una crea la base.
        await cn.ExecuteAsync("EXEC sp_getapplock @Resource = @r, @LockMode = N'Exclusive', @LockOwner = N'Session', @LockTimeout = 120000;",
            new { r = "PV_Crear_" + nombreBase });
        try
        {
            if (await cn.ExecuteScalarAsync<int?>("SELECT DB_ID(@nombreBase);", new { nombreBase }) is not null) return false;
            await cn.ExecuteAsync($"CREATE DATABASE [{nombreBase.Replace("]", "]]")}];");
            return true;
        }
        catch (SqlException ex) when (ex.Number is 262 or 229 or 15247 or 1802)
        {
            throw new RequierePermisosException(
                $"El usuario SQL configurado no puede crear la base {nombreBase}. Escribe una vez un usuario con permiso (no se guarda).", ex);
        }
        finally
        {
            await cn.ExecuteAsync("EXEC sp_releaseapplock @Resource = @r, @LockOwner = N'Session';", new { r = "PV_Crear_" + nombreBase });
        }
    }

    private static string Leer(Assembly asm, string recurso)
    {
        using var s = asm.GetManifestResourceStream(recurso)!;
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    [GeneratedRegex(@"Migraciones\.(?<v>\d{4})_(?<nombre>[^.]+)\.sql$")] private static partial Regex NombreRecurso();
    [GeneratedRegex(@"^\s*GO\s*;?\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase)] private static partial Regex SeparadorGo();
}
