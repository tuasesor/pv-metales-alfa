using ClosedXML.Excel;
using MetalesAlfa.PV.Datos.Repositorios;
using MetalesAlfa.PV.Dominio.Comun;
using MetalesAlfa.PV.Dominio.Costos;
using MetalesAlfa.PV.Dominio.Puertos;
using MetalesAlfa.PV.Dominio.Seguridad;

namespace MetalesAlfa.PV.Integracion.Pruebas;

public class CostosPruebas(BaseDePruebas bd) : IClassFixture<BaseDePruebas>
{
    private static readonly UsuarioPV Admin = new(1, "SUPERVISOR", Rol.Administrador, "01");
    private static readonly UsuarioPV Cajero = new(5, "MARIA", Rol.Cajero, "05");
    private static readonly DateOnly Inicio = new(2027, 1, 1);

    private sealed class ComercialConCostos : IConsultaComercial
    {
        public Task<IReadOnlyList<(string Codigo, string Nombre, decimal Costo)>> CostosActualesAsync(CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<(string, string, decimal)>>(
                [("PL5204", "Placa 1/4\"", 7613.2313m), ("PL5208", "Placa 1/2\"", 16671.67m), ("PL6210", "Placa 5/8\"", 0m)]);
        public Task<ClienteComercial?> ClienteAsync(string c, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<ClienteComercial>> BuscarClientesAsync(string t, int m, CancellationToken ct) => throw new NotImplementedException();
        public Task<ProductoComercial?> ProductoAsync(string c, int l, CancellationToken ct) => throw new NotImplementedException();
        public Task<MetalesAlfa.PV.Dominio.Autorizacion.CreditoCliente> CreditoAsync(int i, CancellationToken ct) => throw new NotImplementedException();
        public Task<IReadOnlyList<DireccionComercial>> DireccionesClienteAsync(int i, CancellationToken ct) => throw new NotImplementedException();
        public Task<DocumentoComercialEncontrado?> DocumentoPorReferenciaAsync(string c, string r, CancellationToken ct) => throw new NotImplementedException();
    }

    [ConSqlFact]
    public async Task Copia_inicial_fecha_de_inicio_y_cambio_posterior()
    {
        var repo = new CostosRepositorio(bd.ConexionPV);
        Assert.Equal(3, await repo.CopiarDesdeComercialAsync(new ComercialConCostos(), Inicio, Admin));

        // Sin fecha de inicio no se considera ningún costo.
        Assert.Null((await repo.VigentesAsync(["pl5204"], Inicio))["PL5204"]);

        await repo.FijarConsiderarDesdeAsync(Inicio, Admin);
        var v = await repo.VigentesAsync(["PL5204", "PL6210", "NOEXISTE"], new DateOnly(2027, 2, 1));
        Assert.Equal(7613.2313m, v["PL5204"]);
        Assert.Null(v["PL6210"]);    // costo 0 = sin costo
        Assert.Null(v["NOEXISTE"]);

        // Ajuste manual a partir de marzo: febrero sigue con el anterior.
        await repo.GuardarAsync([new FilaCosto("pl5204", "Placa 1/4\"", new DateOnly(2027, 3, 1), 8100m)], OrigenCosto.Manual, Admin);
        Assert.Equal(7613.2313m, (await repo.VigentesAsync(["PL5204"], new DateOnly(2027, 2, 28)))["PL5204"]);
        Assert.Equal(8100m, (await repo.VigentesAsync(["PL5204"], new DateOnly(2027, 3, 1)))["PL5204"]);

        // Misma fecha otra vez = corrección, no duplicado.
        await repo.GuardarAsync([new FilaCosto("PL5204", "Placa 1/4\"", new DateOnly(2027, 3, 1), 8050m)], OrigenCosto.Excel, Admin);
        var cat = await repo.CatalogoAsync(new DateOnly(2027, 3, 15));
        Assert.Equal(8050m, cat.Single(c => c.CodigoProducto == "PL5204").Costo);
    }

    [ConSqlFact]
    public async Task Cajero_no_puede_tocar_costos() =>
        await Assert.ThrowsAsync<ReglaNegocioException>(() =>
            new CostosRepositorio(bd.ConexionPV).GuardarAsync([new FilaCosto("X", "", Inicio, 1m)], OrigenCosto.Manual, Cajero));

    [Fact]
    public void Excel_ida_y_vuelta()
    {
        var filas = new[] { new FilaCosto("PL5204", "Placa 1/4\"", Inicio, 7613.2313m), new FilaCosto("PL5208", "Placa 1/2\"", Inicio, 16671.67m) };
        using var ms = new MemoryStream();
        ExcelCostos.Exportar(filas, ms);
        ms.Position = 0;
        var r = ExcelCostos.Leer(ms);
        Assert.False(r.HayErrores);
        Assert.Equal(filas, r.Filas);
    }

    [Fact]
    public void Excel_con_errores_por_renglon_y_fecha_por_omision()
    {
        using var libro = new XLWorkbook();
        var h = libro.AddWorksheet("Hoja1");
        h.Cell(1, 1).Value = "codigo"; h.Cell(1, 2).Value = "COSTO";   // sin fecha ni nombre, sin acentos
        h.Cell(2, 1).Value = "pl5204"; h.Cell(2, 2).Value = 7700;
        h.Cell(3, 1).Value = "PL5208"; h.Cell(3, 2).Value = "abc";
        h.Cell(4, 1).Value = "PL6210"; h.Cell(4, 2).Value = -5;
        using var ms = new MemoryStream();
        libro.SaveAs(ms);
        ms.Position = 0;
        var r = ExcelCostos.Leer(ms, Inicio);
        Assert.Equal("PL5204", Assert.Single(r.Filas).CodigoProducto);
        Assert.Equal([3, 4], r.Errores.Select(e => e.Renglon));
    }
}
