using Dapper;
using MetalesAlfa.PV.Datos.Migraciones;
using MetalesAlfa.PV.Datos.Repositorios;
using MetalesAlfa.PV.Dominio.Comun;
using MetalesAlfa.PV.Dominio.Documentos;
using MetalesAlfa.PV.Dominio.Domicilios;
using MetalesAlfa.PV.Dominio.Seguridad;
using Microsoft.Data.SqlClient;

namespace MetalesAlfa.PV.Integracion.Pruebas;

public class MigracionYRepositoriosPruebas(BaseDePruebas bd) : IClassFixture<BaseDePruebas>
{
    private static readonly UsuarioPV Cajero = new(5, "MARIA", Rol.Cajero, "05");
    private static readonly UsuarioPV Supervisor = new(3, "ROCIO", Rol.Supervisor, "03");
    private static readonly Porcentaje Iva = Porcentaje.DesdePuntos(16);

    [Fact]
    public void Divide_lotes_por_GO()
    {
        var lotes = MigradorBase.DividirLotes("SELECT 1\nGO\n  go  \nSELECT 2;\nGO;\nSELECT 'GOTO'");
        Assert.Equal(["SELECT 1", "SELECT 2;", "SELECT 'GOTO'"], lotes);
    }

    [Fact]
    public void Migraciones_incluidas_en_orden() =>
        Assert.Equal(1, MigradorBase.MigracionesIncluidas()[0].Version);

    [ConSqlFact]
    public async Task Migrar_dos_veces_no_hace_nada_la_segunda()
    {
        var r = await new MigradorBase(bd.Maestra, bd.PV, bd.Nombre, "CAJA-02").AsegurarAsync();
        Assert.False(r.BaseCreada);
        Assert.Empty(r.Aplicadas);
        Assert.Equal(MigradorBase.VersionMasReciente, r.VersionActual);
    }

    [ConSqlFact]
    public async Task Dos_cajas_arrancando_al_mismo_tiempo()
    {
        var nombre = bd.Nombre + "_X";
        var pv = bd.Cadena(nombre);
        try
        {
            var tareas = Enumerable.Range(1, 4).Select(i => new MigradorBase(bd.Maestra, pv, nombre, $"CAJA-0{i}").AsegurarAsync());
            var r = await Task.WhenAll(tareas);
            Assert.Single(r, x => x.BaseCreada);
            Assert.Single(r, x => x.Aplicadas.Count > 0);
        }
        finally
        {
            SqlConnection.ClearAllPools();
            await using var cn = new SqlConnection(bd.Maestra);
            await cn.ExecuteAsync($"IF DB_ID('{nombre}') IS NOT NULL BEGIN ALTER DATABASE [{nombre}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{nombre}]; END");
        }
    }

    [ConSqlFact]
    public async Task Clave_de_soporte_inicial_y_cambio()
    {
        var repo = new CatalogosRepositorio(bd.ConexionPV);
        var h = await repo.ValorAsync("Soporte.ClaveHash");
        Assert.True(h == MetalesAlfa.PV.Datos.Configuracion.ClaveSoporte.HashPorOmision || h!.StartsWith("pbkdf2-sha256$"));
        var nuevo = MetalesAlfa.PV.Datos.Configuracion.ClaveSoporte.Crear("Integracion2026");
        await repo.GuardarValorAsync("Soporte.ClaveHash", nuevo);
        Assert.Equal(nuevo, await repo.ValorAsync("Soporte.ClaveHash"));
        await repo.GuardarValorAsync("Soporte.ClaveHash", MetalesAlfa.PV.Datos.Configuracion.ClaveSoporte.HashPorOmision);
    }

    [ConSqlFact]
    public async Task Catalogos_importados_de_los_XML()
    {
        var repo = new CatalogosRepositorio(bd.ConexionPV);
        var calibres = await repo.CalibresAsync();
        Assert.Equal(14, calibres.Count);    // PL5201 y PL5202 desactivados (no existen en Comercial)
        Assert.DoesNotContain(calibres, c => c.Calibre.CodigoProducto is "PL5201" or "PL5202");
        Assert.Contains(calibres, c => c.Calibre.Dieciseisavos == 10 && c.Calibre.CodigoProducto == "PL6210");
        Assert.All(calibres, c => Assert.Equal(12.5m, c.Material.FactorKgM2Por16));
        Assert.Equal(16m, (await repo.ResolutorIvaAsync()).Resolver().Puntos);
        var concepto = await repo.ConceptoAsync(TipoDocumento.Remision, credito: true);
        Assert.Equal(("821", "RCR"), (concepto!.CodigoConcepto, concepto.Serie));
        var admin = await repo.UsuarioAsync(1, "supervisor");
        Assert.Equal(Rol.Administrador, admin.Rol);
        Assert.Contains("PL5204", await repo.CodigosDivisiblesAsync());

        // El Administrador lo puede reactivar después (y el cajero no).
        var pl5201 = new MetalesAlfa.PV.Dominio.Placas.Calibre(1, "1/16\"", "pl5201", "sc01", 0.20m);
        await Assert.ThrowsAsync<ReglaNegocioException>(() => repo.GuardarCalibreAsync("ACERO", pl5201, true, Cajero));
        await repo.GuardarCalibreAsync("acero", pl5201, true, admin);
        Assert.Contains("PL5201", await repo.CodigosDivisiblesAsync());
        await repo.GuardarCalibreAsync("ACERO", pl5201, false, admin);
        Assert.DoesNotContain("PL5201", await repo.CodigosDivisiblesAsync());
    }

    [ConSqlFact]
    public async Task Documento_ida_y_vuelta_con_bitacora()
    {
        var repo = new DocumentoRepositorio(bd.ConexionPV);
        var d = new Documento(TipoDocumento.Remision, true, "CL0458", "CAJA-02");
        var placa = new Partida("PL5204", "Placa 1/4\"", 297.68m, 28.5m, Iva) { CostoUnitario = 23.10m, SePuedePartir = true, Kilos = 297.68m, Referencia = "2 Pz Placa" };
        var angulo = new Partida("ANG-1414", "Ángulo", 10m, 342m, Iva) { CostoUnitario = 298.40m };
        d.AgregarPartida(placa, Cajero);
        d.AgregarPartida(angulo, Cajero);
        d.SolicitarDescuento(angulo, Porcentaje.DesdePuntos(8), Cajero);
        d.EnviarARevision(Cajero, "Pide 8%");

        await repo.GuardarAsync(d, Cajero, "CAJA-02");
        Assert.True(d.Folio > 0);
        Assert.Contains(await repo.ListarAsync(EstadoDocumento.EnRevision), r => r.Folio == d.Folio);

        var leido = (await repo.ObtenerAsync(d.Folio))!;
        Assert.Equal(EstadoDocumento.EnRevision, leido.Estado);
        Assert.Equal(MotivoRevision.Descuento, leido.MotivosPendientes);
        Assert.Equal(d.Total, leido.Total);
        Assert.Equal(0.08m, leido.Partidas[1].DescuentoSolicitado.Fraccion);

        var p = leido.Partidas[1];
        leido.AplicarDescuento(p, Porcentaje.DesdePuntos(8), Supervisor);
        leido.AutorizarYDevolver(Supervisor, "OK");
        await repo.GuardarAsync(leido, Supervisor, "CAJA-SUP");

        var otraVez = (await repo.ObtenerAsync(d.Folio))!;
        Assert.Equal(EstadoDocumento.DevueltoACaja, otraVez.Estado);
        Assert.Equal(273.60m, otraVez.Descuento);
        Assert.Equal(2, otraVez.Partidas.Count);

        var bitacora = await repo.BitacoraAsync(d.Folio);
        Assert.Equal(3, bitacora.Count); // enviado, descuento, autorizado
        await using var cn = bd.ConexionPV();
        Assert.Equal(0.16m, await cn.ExecuteScalarAsync<decimal>("SELECT MAX(TasaIva) FROM pv_Movimientos"));
        Assert.Equal($"PV4-{d.Folio}", await cn.ExecuteScalarAsync<string>("SELECT ReferenciaComercial FROM pv_Documentos WHERE Folio = @f", new { f = d.Folio }));
    }

    [ConSqlFact]
    public async Task Misma_direccion_en_dos_tickets_es_una_sola_alta()
    {
        var repo = new DomiciliosRepositorio(bd.ConexionPV);
        var a = new Direccion("Av del Mar", "#1820", "", "Tellería", "82017", "Mazatlán", "Mazatlán", "Sinaloa");
        var b = new Direccion("AVENIDA DEL MAR", "1820", "", "TELLERIA", "82017", "MAZATLAN", "MAZATLAN", "SINALOA");
        var id1 = await repo.RegistrarUsoAsync("CL0458", a, "6691010101", null);
        var id2 = await repo.RegistrarUsoAsync("cl0458", b, null, "23.2115,-106.4210");
        Assert.Equal(id1, id2);
        var lista = await repo.DelClienteAsync("CL0458", "del mar");
        var dom = Assert.Single(lista);
        Assert.Equal(2, dom.Usos);
        Assert.Equal("6691010101", dom.Telefono);
        Assert.Equal("23.2115,-106.4210", dom.Ubicacion);
        Assert.Empty(await repo.DelClienteAsync("CL0458", "tacuba"));
    }
}
