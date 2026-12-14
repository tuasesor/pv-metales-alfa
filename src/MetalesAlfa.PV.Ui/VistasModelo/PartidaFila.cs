using MetalesAlfa.PV.Dominio.Documentos;

namespace MetalesAlfa.PV.Ui.VistasModelo;

/// <summary>Renglón de la rejilla principal (solo lectura; se reconstruye al cambiar la partida).</summary>
public sealed record PartidaFila(int Numero, Partida Partida)
{
    public string Codigo => Partida.Codigo;
    public string Descripcion => Partida.Descripcion;
    public string? Referencia => Partida.Referencia;
    public string Cantidad => Partida.Cantidad.ToString("N6");
    public string Precio => Partida.PrecioUnitario.ToString("N4");
    public string Descuento => Partida.Descuento.Puntos.ToString("N2");
    public string Importe => Partida.Importe.ToString("N2");
    public string Kilos => Partida.Kilos.ToString("N2");
    public string Metros => Partida.Metros.ToString("N2");
    public string Total => Partida.Total.ToString("N2");
}
