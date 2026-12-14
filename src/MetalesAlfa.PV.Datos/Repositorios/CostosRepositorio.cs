using System.Globalization;
using ClosedXML.Excel;
using Dapper;
using MetalesAlfa.PV.Dominio.Costos;
using MetalesAlfa.PV.Dominio.Puertos;
using MetalesAlfa.PV.Dominio.Seguridad;
using Microsoft.Data.SqlClient;

namespace MetalesAlfa.PV.Datos.Repositorios;

/// <summary>Catálogo de costos propio, independiente de Comercial (migración 0002).</summary>
public sealed class CostosRepositorio(Func<SqlConnection> conexionPV)
{
    public async Task<DateOnly?> ConsiderarDesdeAsync()
    {
        await using var cn = conexionPV();
        var v = await cn.ExecuteScalarAsync<string?>("SELECT Valor FROM dbo.pv_Configuracion WHERE Clave = N'Costos.ConsiderarDesde';");
        return DateOnly.TryParseExact(v, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : null;
    }

    public async Task FijarConsiderarDesdeAsync(DateOnly? fecha, UsuarioPV usuario)
    {
        PoliticaPermisos.Exigir(usuario, Accion.Configurar);
        await using var cn = conexionPV();
        await cn.ExecuteAsync("UPDATE dbo.pv_Configuracion SET Valor = @v WHERE Clave = N'Costos.ConsiderarDesde';",
            new { v = fecha?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "" });
    }

    /// <summary>Costo vigente por pieza para varios productos (null = sin costo → sin descuento máximo).</summary>
    public async Task<IReadOnlyDictionary<string, decimal?>> VigentesAsync(IEnumerable<string> codigos, DateOnly fecha)
    {
        var lista = codigos.Select(c => c.Trim().ToUpperInvariant()).Distinct().ToList();
        var desde = await ConsiderarDesdeAsync();
        await using var cn = conexionPV();
        var filas = (await cn.QueryAsync<(string CodigoProducto, string Nombre, DateTime VigenteDesde, decimal Costo)>("""
            SELECT CodigoProducto, Nombre, VigenteDesde, Costo FROM dbo.pv_CostosProducto
            WHERE CodigoProducto IN @lista AND VigenteDesde <= @fecha;
            """, new { lista, fecha = fecha.ToDateTime(TimeOnly.MinValue) }))
            .Select(f => new FilaCosto(f.CodigoProducto, f.Nombre, DateOnly.FromDateTime(f.VigenteDesde), f.Costo))
            .ToLookup(f => f.CodigoProducto);
        return lista.ToDictionary(c => c, c => ReglasCostos.Vigente(filas[c], fecha, desde));
    }

    /// <summary>Alta o corrección: si ya hay costo para ese producto y fecha, se reemplaza.</summary>
    public async Task<int> GuardarAsync(IEnumerable<FilaCosto> filas, OrigenCosto origen, UsuarioPV usuario)
    {
        PoliticaPermisos.Exigir(usuario, Accion.Configurar);
        await using var cn = conexionPV();
        await cn.OpenAsync();
        await using var tx = (SqlTransaction)await cn.BeginTransactionAsync();
        var n = 0;
        foreach (var f in filas)
        {
            n += await cn.ExecuteAsync("""
                MERGE dbo.pv_CostosProducto AS t
                USING (SELECT @CodigoProducto AS CodigoProducto, @VigenteDesde AS VigenteDesde) AS s
                ON t.CodigoProducto = s.CodigoProducto AND t.VigenteDesde = s.VigenteDesde
                WHEN MATCHED THEN UPDATE SET Costo = @Costo, Nombre = @Nombre, Origen = @origen, IdUsuario = @id, FechaCaptura = SYSDATETIME()
                WHEN NOT MATCHED THEN INSERT (CodigoProducto, Nombre, VigenteDesde, Costo, Origen, IdUsuario)
                    VALUES (@CodigoProducto, @Nombre, @VigenteDesde, @Costo, @origen, @id);
                """, new
            {
                f.CodigoProducto, f.Nombre, VigenteDesde = f.VigenteDesde.ToDateTime(TimeOnly.MinValue), f.Costo,
                origen = (byte)origen, id = usuario.IdUsuarioComercial
            }, tx);
        }
        await tx.CommitAsync();
        return n;
    }

    /// <summary>Carga inicial: copia tal cual los costos actuales de Comercial con la fecha indicada.</summary>
    public async Task<int> CopiarDesdeComercialAsync(IConsultaComercial comercial, DateOnly vigenteDesde, UsuarioPV usuario)
    {
        var costos = await comercial.CostosActualesAsync();
        return await GuardarAsync(costos.Select(c => new FilaCosto(c.Codigo, c.Nombre, vigenteDesde, c.Costo)), OrigenCosto.CopiaComercial, usuario);
    }

    /// <summary>Costos vigentes a una fecha, para exportar a Excel, editar y volver a importar.</summary>
    public async Task<IReadOnlyList<FilaCosto>> CatalogoAsync(DateOnly fecha)
    {
        await using var cn = conexionPV();
        var filas = await cn.QueryAsync<(string CodigoProducto, string Nombre, DateTime VigenteDesde, decimal Costo)>("""
            SELECT c.CodigoProducto, c.Nombre, c.VigenteDesde, c.Costo FROM dbo.pv_CostosProducto c
            WHERE c.VigenteDesde = (SELECT MAX(x.VigenteDesde) FROM dbo.pv_CostosProducto x
                                    WHERE x.CodigoProducto = c.CodigoProducto AND x.VigenteDesde <= @fecha)
            ORDER BY c.CodigoProducto;
            """, new { fecha = fecha.ToDateTime(TimeOnly.MinValue) });
        return filas.Select(f => new FilaCosto(f.CodigoProducto, f.Nombre, DateOnly.FromDateTime(f.VigenteDesde), f.Costo)).ToList();
    }
}

/// <summary>Excel de costos: columnas Código, Nombre, Fecha, Costo (en cualquier orden, encabezados en el renglón 1).</summary>
public static class ExcelCostos
{
    private static readonly string[] Encabezados = ["Código", "Nombre", "Fecha", "Costo"];

    public static void Exportar(IEnumerable<FilaCosto> filas, Stream destino)
    {
        using var libro = new XLWorkbook();
        var hoja = libro.AddWorksheet("Costos");
        for (var i = 0; i < Encabezados.Length; i++) hoja.Cell(1, i + 1).Value = Encabezados[i];
        var r = 2;
        foreach (var f in filas)
        {
            hoja.Cell(r, 1).Value = f.CodigoProducto;
            hoja.Cell(r, 2).Value = f.Nombre;
            hoja.Cell(r, 3).Value = f.VigenteDesde.ToDateTime(TimeOnly.MinValue);
            hoja.Cell(r, 4).Value = f.Costo;
            r++;
        }
        var tabla = hoja.Range(1, 1, Math.Max(r - 1, 2), 4).CreateTable("Costos");
        tabla.Theme = XLTableTheme.TableStyleMedium2;   // renglones alternados, como Excel
        hoja.Column(3).Style.DateFormat.Format = "dd/mm/yyyy";
        hoja.Column(4).Style.NumberFormat.Format = "#,##0.0000";
        hoja.Columns().AdjustToContents();
        libro.SaveAs(destino);
    }

    public static ResultadoLecturaCostos Leer(Stream origen, DateOnly? fechaPorOmision = null)
    {
        using var libro = new XLWorkbook(origen);
        var hoja = libro.Worksheets.First();
        var columnas = hoja.Row(1).CellsUsed().ToDictionary(c => Normalizar(c.GetString()), c => c.Address.ColumnNumber);
        int? Col(params string[] nombres) => nombres.Select(Normalizar).Where(columnas.ContainsKey).Select(n => (int?)columnas[n]).FirstOrDefault();
        var cCodigo = Col("Código", "Codigo", "Clave");
        var cNombre = Col("Nombre", "Descripción", "Descripcion");
        var cFecha = Col("Fecha", "Vigente desde", "VigenteDesde");
        var cCosto = Col("Costo", "Costo pieza");

        var filas = new List<FilaCosto>();
        var errores = new List<ErrorImportacion>();
        if (cCodigo is null || cCosto is null)
        {
            errores.Add(new ErrorImportacion(1, "El renglón 1 debe tener al menos las columnas «Código» y «Costo»."));
            return new ResultadoLecturaCostos(filas, errores);
        }

        foreach (var row in hoja.RowsUsed().Skip(1))
        {
            var n = row.RowNumber();
            var codigo = row.Cell(cCodigo.Value).GetString().Trim();
            if (codigo.Length == 0) continue;
            try
            {
                if (!row.Cell(cCosto.Value).TryGetValue<decimal>(out var costo))
                    throw new FormatException($"el costo «{row.Cell(cCosto.Value).GetString()}» no es un número");
                DateOnly fecha;
                if (cFecha is { } cf && !row.Cell(cf).IsEmpty())
                {
                    if (!row.Cell(cf).TryGetValue<DateTime>(out var dt)) throw new FormatException("la fecha no es válida");
                    fecha = DateOnly.FromDateTime(dt);
                }
                else fecha = fechaPorOmision ?? throw new FormatException("falta la fecha");
                filas.Add(new FilaCosto(codigo, cNombre is { } cn ? row.Cell(cn).GetString() : "", fecha, costo));
            }
            catch (Exception ex) when (ex is FormatException or MetalesAlfa.PV.Dominio.Comun.ReglaNegocioException)
            {
                errores.Add(new ErrorImportacion(n, $"{codigo}: {ex.Message}"));
            }
        }
        var repetidos = filas.GroupBy(f => (f.CodigoProducto, f.VigenteDesde)).Where(g => g.Count() > 1);
        foreach (var g in repetidos) errores.Add(new ErrorImportacion(0, $"{g.Key.CodigoProducto} viene {g.Count()} veces con la misma fecha."));
        return new ResultadoLecturaCostos(filas, errores);
    }

    private static string Normalizar(string s) =>
        new string(s.Trim().ToUpperInvariant().Normalize(System.Text.NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && c != ' ').ToArray());
}
