using Microsoft.Data.SqlClient;
using MetalesAlfa.PV.Datos.Migraciones;

namespace MetalesAlfa.PV.Integracion.Pruebas;

/// <summary>
/// Pruebas contra un SQL Server real. Se activan con la variable PV_PRUEBAS_SQL
/// (p. ej. "Server=localhost\COMPAC;User Id=sa;Password=...;TrustServerCertificate=true").
/// Cada corrida crea una base temporal y la borra al terminar. Nunca toca adMetalesAlfa.
/// </summary>
public sealed class BaseDePruebas : IAsyncLifetime
{
    public static string? Servidor => Environment.GetEnvironmentVariable("PV_PRUEBAS_SQL");
    public string Nombre { get; } = $"PV_Pruebas_{Guid.NewGuid():N}"[..24];
    public string Maestra => Cadena("master");
    public string PV => Cadena(Nombre);
    public string ComercialFalsa => Cadena(Nombre + "_COM");

    public string Cadena(string baseDatos) =>
        new SqlConnectionStringBuilder(Servidor) { InitialCatalog = baseDatos, TrustServerCertificate = true }.ConnectionString;

    public SqlConnection ConexionPV() => new(PV);

    public async Task InitializeAsync()
    {
        if (Servidor is null) return;
        await new MigradorBase(Maestra, PV, Nombre, "PRUEBAS").AsegurarAsync();
    }

    public async Task DisposeAsync()
    {
        if (Servidor is null) return;
        SqlConnection.ClearAllPools();
        await using var cn = new SqlConnection(Maestra);
        await cn.OpenAsync();
        foreach (var b in new[] { Nombre, Nombre + "_COM" })
            await new SqlCommand($"IF DB_ID('{b}') IS NOT NULL BEGIN ALTER DATABASE [{b}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{b}]; END", cn).ExecuteNonQueryAsync();
    }
}

/// <summary>Se salta la prueba si no hay servidor configurado.</summary>
public sealed class ConSqlFactAttribute : FactAttribute
{
    public ConSqlFactAttribute()
    {
        if (BaseDePruebas.Servidor is null) Skip = "Define PV_PRUEBAS_SQL para correr pruebas contra SQL Server.";
    }
}
