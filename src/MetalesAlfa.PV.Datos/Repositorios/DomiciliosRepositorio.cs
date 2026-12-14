using Dapper;
using MetalesAlfa.PV.Dominio.Domicilios;
using Microsoft.Data.SqlClient;

namespace MetalesAlfa.PV.Datos.Repositorios;

public sealed record DomicilioPV(long IdDomicilio, Direccion Direccion, string? Telefono, string? Ubicacion, int Usos, DateTime? UltimoUso);

/// <summary>Catálogo de direcciones de entrega por cliente: una sola alta por dirección (secc. 18).</summary>
public sealed class DomiciliosRepositorio(Func<SqlConnection> conexionPV)
{
    public async Task<IReadOnlyList<DomicilioPV>> DelClienteAsync(string codigoCliente, string? filtro = null)
    {
        await using var cn = conexionPV();
        var filas = await cn.QueryAsync<Fila>(
            "SELECT * FROM dbo.pv_Domicilios WHERE CodigoCliente = @codigoCliente ORDER BY UltimoUso DESC, Usos DESC;",
            new { codigoCliente = codigoCliente.ToUpperInvariant() });
        return filas.Select(Convertir)
            .Where(d => string.IsNullOrWhiteSpace(filtro) || NormalizadorDireccion.Coincide(d.Direccion, d.Telefono, filtro))
            .ToList();
    }

    /// <summary>Si la dirección ya existe (misma llave) suma un uso; si no, la da de alta. Devuelve el id.</summary>
    public async Task<long> RegistrarUsoAsync(string codigoCliente, Direccion d, string? telefono, string? ubicacion)
    {
        await using var cn = conexionPV();
        return await cn.ExecuteScalarAsync<long>("""
            MERGE dbo.pv_Domicilios WITH (HOLDLOCK) AS t
            USING (SELECT @CodigoCliente AS CodigoCliente, @Llave AS Llave) AS s
            ON t.CodigoCliente = s.CodigoCliente AND t.Llave = s.Llave
            WHEN MATCHED THEN UPDATE SET Usos = t.Usos + 1, UltimoUso = SYSDATETIME(),
                Telefono = COALESCE(@Telefono, t.Telefono), Ubicacion = COALESCE(@Ubicacion, t.Ubicacion)
            WHEN NOT MATCHED THEN INSERT (CodigoCliente, Calle, NumeroExterior, NumeroInterior, Colonia, CodigoPostal, Municipio,
                Ciudad, Estado, Pais, Telefono, Ubicacion, Llave, Usos, UltimoUso)
                VALUES (@CodigoCliente, @Calle, @NumeroExterior, @NumeroInterior, @Colonia, @CodigoPostal, @Municipio,
                @Ciudad, @Estado, @Pais, @Telefono, @Ubicacion, @Llave, 1, SYSDATETIME())
            OUTPUT inserted.IdDomicilio;
            """, new
        {
            CodigoCliente = codigoCliente.ToUpperInvariant(),
            Calle = d.Calle.Trim().ToUpperInvariant(), NumeroExterior = d.NumeroExterior.Trim().ToUpperInvariant(),
            NumeroInterior = d.NumeroInterior.Trim().ToUpperInvariant(), Colonia = d.Colonia.Trim().ToUpperInvariant(),
            CodigoPostal = d.CodigoPostal.Trim(), Municipio = d.Municipio.Trim().ToUpperInvariant(),
            Ciudad = d.Ciudad.Trim().ToUpperInvariant(), Estado = d.Estado.Trim().ToUpperInvariant(),
            Pais = d.Pais.Trim().ToUpperInvariant(), Telefono = telefono, Ubicacion = ubicacion, d.Llave
        });
    }

    public async Task GuardarEnvioAsync(long folio, long? idDomicilio, DatosEnvio envio, bool qrEnRemision, bool guardarEnCliente)
    {
        await using var cn = conexionPV();
        await cn.ExecuteAsync("""
            DECLARE @id bigint = (SELECT IdDocumento FROM dbo.pv_Documentos WHERE Folio = @folio);
            MERGE dbo.pv_DocumentoEnvio AS t USING (SELECT @id AS IdDocumento) AS s ON t.IdDocumento = s.IdDocumento
            WHEN MATCHED THEN UPDATE SET IdDomicilio = @idDomicilio, Recibe = @Recibe, Telefono = @Telefono,
                Referencias = @Referencias, PesoKg = @PesoKg, QrEnRemision = @qrEnRemision, GuardarEnCliente = @guardarEnCliente
            WHEN NOT MATCHED THEN INSERT (IdDocumento, IdDomicilio, Recibe, Telefono, Referencias, PesoKg, QrEnRemision, GuardarEnCliente)
                VALUES (@id, @idDomicilio, @Recibe, @Telefono, @Referencias, @PesoKg, @qrEnRemision, @guardarEnCliente);
            """, new { folio, idDomicilio, envio.Recibe, envio.Telefono, envio.Referencias, envio.PesoKg, qrEnRemision, guardarEnCliente });
    }

    private static DomicilioPV Convertir(Fila f) => new(f.IdDomicilio,
        new Direccion(f.Calle, f.NumeroExterior, f.NumeroInterior, f.Colonia, f.CodigoPostal.Trim(), f.Municipio, f.Ciudad, f.Estado, f.Pais),
        f.Telefono, f.Ubicacion, f.Usos, f.UltimoUso);

    private sealed class Fila
    {
        public long IdDomicilio { get; init; }
        public string Calle { get; init; } = "";
        public string NumeroExterior { get; init; } = "";
        public string NumeroInterior { get; init; } = "";
        public string Colonia { get; init; } = "";
        public string CodigoPostal { get; init; } = "";
        public string Municipio { get; init; } = "";
        public string Ciudad { get; init; } = "";
        public string Estado { get; init; } = "";
        public string Pais { get; init; } = "";
        public string? Telefono { get; init; }
        public string? Ubicacion { get; init; }
        public int Usos { get; init; }
        public DateTime? UltimoUso { get; init; }
    }
}
