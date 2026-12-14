using MetalesAlfa.PV.Dominio.Remisiones;

namespace MetalesAlfa.PV.Dominio.Pruebas;

public class ParticionPruebas
{
    private static readonly LineaParticion Lamina = new("LAM-C18", "Lámina negra cal. 18", "PZ", 1m, 1900m, SePuedePartir: true);
    private static readonly LineaParticion Candados = new("CAN-50", "Candado latón 50 mm", "PZ", 3m, 500m, SePuedePartir: false);
    private static readonly LineaParticion Malla = new("MAL-CIC", "Malla ciclónica rollo", "ROLLO", 1m, 2450m, SePuedePartir: false);

    [Fact]
    public void Ejemplo_de_Jose_Antonio_candados_enteros_y_lamina_partida()
    {
        var s = new ParticionadorRemisiones().Simular([Lamina, Candados]);

        Assert.Equal(2, s.Remisiones.Count);
        var r1 = s.Remisiones[0];
        Assert.Equal(3m, r1.Partes.Single(p => p.Linea.Codigo == "CAN-50").Cantidad);
        Assert.True(r1.Partes.Single(p => p.Linea.Codigo == "LAM-C18").EsParcial);
        Assert.InRange(r1.Total, 1999.50m, 2000m);
        Assert.Equal(1m, s.Remisiones.SelectMany(r => r.Partes).Where(p => p.Linea.Codigo == "LAM-C18").Sum(p => p.Cantidad));
        Assert.Empty(s.Sugerencias);
        Assert.False(s.HayExcedidas);
    }

    [Fact]
    public void Entero_mayor_al_tope_se_sugiere_y_no_se_parte_solo()
    {
        var s = new ParticionadorRemisiones().Simular([Lamina, Candados, Malla]);
        Assert.Single(s.Sugerencias);
        Assert.Equal(3, s.Remisiones.Count);
        var ultima = s.Remisiones[^1];
        Assert.True(ultima.ExcedeTope);
        Assert.Equal("MAL-CIC", ultima.Partes.Single().Linea.Codigo);
    }

    [Fact]
    public void Si_se_acepta_la_sugerencia_la_malla_rellena()
    {
        var s = new ParticionadorRemisiones().Simular([Lamina, Candados, Malla], new HashSet<string> { "MAL-CIC" });
        Assert.Equal(3, s.Remisiones.Count);
        Assert.False(s.HayExcedidas);
        Assert.InRange(s.Remisiones[1].Total, 1999m, 2000m);
        Assert.Equal(1m, s.Remisiones.SelectMany(r => r.Partes).Where(p => p.Linea.Codigo == "MAL-CIC").Sum(p => p.Cantidad));
        Assert.InRange(s.Total, 5849.90m, 5850.10m);
    }

    [Fact]
    public void Todo_cabe_en_una_sola_remision()
    {
        var s = new ParticionadorRemisiones().Simular([Candados with { Cantidad = 2 }]);
        Assert.Single(s.Remisiones);
        Assert.Equal(1000m, s.Total);
    }

    [Fact]
    public void Enteros_se_acomodan_de_mayor_a_menor()
    {
        var a = new LineaParticion("A", "A", "PZ", 2m, 1200m, false);
        var b = new LineaParticion("B", "B", "PZ", 2m, 800m, false);
        var s = new ParticionadorRemisiones().Simular([b, a]);
        // 1200+800 | 1200+800
        Assert.Equal(2, s.Remisiones.Count);
        Assert.All(s.Remisiones, r => Assert.Equal(2000m, r.Total));
    }

    [Fact]
    public void Prueba_aleatoria_conserva_cantidades_y_respeta_el_tope()
    {
        var rnd = new Random(2026);
        for (var caso = 0; caso < 300; caso++)
        {
            var lineas = Enumerable.Range(0, rnd.Next(1, 8)).Select(i => new LineaParticion(
                $"P{i}", $"P{i}", "PZ",
                rnd.Next(0, 3) == 0 ? Math.Round((decimal)rnd.NextDouble() * 200m, 2) + 0.01m : rnd.Next(1, 6),
                Math.Round((decimal)rnd.NextDouble() * 1900m, 4) + 1m,
                rnd.Next(0, 2) == 0)).ToList();

            var s = new ParticionadorRemisiones().Simular(lineas);

            foreach (var l in lineas)
                Assert.Equal(l.Cantidad, s.Remisiones.SelectMany(r => r.Partes).Where(p => ReferenceEquals(p.Linea, l)).Sum(p => p.Cantidad));
            Assert.All(s.Remisiones, r => Assert.True(r.Total <= 2000m, $"Remisión {r.Numero} = {r.Total}"));
            Assert.All(s.Remisiones, r => Assert.NotEmpty(r.Partes));
        }
    }
}
