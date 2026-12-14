using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MetalesAlfa.PV.Dominio.Comun;
using MetalesAlfa.PV.Dominio.Documentos;
using MetalesAlfa.PV.Dominio.Impuestos;
using MetalesAlfa.PV.Dominio.Placas;
using MetalesAlfa.PV.Dominio.Puertos;
using MetalesAlfa.PV.Dominio.Seguridad;
using MetalesAlfa.PV.Ui.Estilos;

namespace MetalesAlfa.PV.Ui.VistasModelo;

/// <summary>Campos de la línea de captura, en el orden del Enter.</summary>
public enum CampoCaptura { Codigo, Cantidad, Kilos, Metros, Descuento, Agregar }

/// <summary>Pantalla principal: encabezado, línea de captura, partidas y totales.</summary>
public sealed partial class PrincipalVM : ObservableObject
{
    private readonly IConsultaComercial _comercial;
    private readonly ResolutorIva _iva;
    private readonly Func<Documento, Task>? _guardar;
    private ProductoComercial? _producto;
    private bool _recalculando;

    public PrincipalVM(IConsultaComercial comercial, UsuarioPV usuario, string caja, ResolutorIva iva,
        ClienteComercial clienteInicial, Func<Documento, Task>? guardar = null)
    {
        _comercial = comercial;
        _iva = iva;
        _guardar = guardar;
        Usuario = usuario;
        Caja = caja;
        Cliente = clienteInicial;
        Documento = new Documento(TipoDocumento.Remision, false, clienteInicial.Codigo, caja);
    }

    public UsuarioPV Usuario { get; }
    public string Caja { get; }
    public string UsuarioTexto => $"{Usuario.Rol.ToString().ToUpperInvariant()} · {Usuario.Nombre} · Agente {Usuario.CodigoAgente} · {Caja}";
    public bool PuedeDescontar => PoliticaPermisos.Puede(Usuario.Rol, Accion.AplicarDescuento);

    public Documento Documento { get; private set; }
    public ObservableCollection<PartidaFila> Partidas { get; } = [];

    [ObservableProperty] public partial ClienteComercial Cliente { get; set; }
    [ObservableProperty] public partial TipoDocumento Tipo { get; set; } = TipoDocumento.Remision;
    [ObservableProperty] public partial bool Credito { get; set; }

    // ---- Línea de captura ----
    [ObservableProperty] public partial string CodigoCaptura { get; set; } = "";
    [ObservableProperty] public partial string DescripcionCaptura { get; set; } = "";
    [ObservableProperty] public partial decimal CantidadCaptura { get; set; }
    [ObservableProperty] public partial decimal KilosCaptura { get; set; }
    [ObservableProperty] public partial decimal MetrosCaptura { get; set; }
    [ObservableProperty] public partial decimal DescuentoCaptura { get; set; }
    [ObservableProperty] public partial bool KilosHabilitado { get; set; }
    [ObservableProperty] public partial bool MetrosHabilitado { get; set; }
    [ObservableProperty] public partial string? Mensaje { get; set; }
    [ObservableProperty] public partial bool MensajeEsError { get; set; }
    [ObservableProperty] public partial PartidaFila? PartidaSeleccionada { get; set; }
    [ObservableProperty] public partial TemaPV Tema { get; set; } = TemaPV.Claro;

    public string Importe => Documento.Importe.ToString("C2");
    public string Descuento => "− " + Documento.Descuento.ToString("C2");
    public string Subtotal => Documento.Subtotal.ToString("C2");
    public string Iva => Documento.Iva.ToString("C2");
    public string Total => Documento.Total.ToString("C2");
    public string PesoTotal => Documento.Kilos.ToString("N2") + " kg";
    public string NumPartidas => Documento.Partidas.Count.ToString();
    public string Estado => Documento.Estado switch
    {
        EstadoDocumento.Borrador => "BORRADOR",
        EstadoDocumento.EnRevision => "EN REVISIÓN",
        EstadoDocumento.DevueltoACaja => "DEVUELTO A CAJA",
        EstadoDocumento.Guardado => "GUARDADO",
        EstadoDocumento.Exportado => "EXPORTADO",
        EstadoDocumento.Cancelado => "CANCELADO",
        var e => e.ToString().ToUpperInvariant(),
    };
    public string FolioTexto => Documento.Folio == 0 ? "Nuevo" : Documento.Folio.ToString();

    /// <summary>A qué campo pasa el Enter (como la v3: se brinca kg y metros si el producto no los maneja).</summary>
    public CampoCaptura Siguiente(CampoCaptura actual)
    {
        var orden = new List<CampoCaptura> { CampoCaptura.Codigo, CampoCaptura.Cantidad };
        if (KilosHabilitado) orden.Add(CampoCaptura.Kilos);
        if (MetrosHabilitado) orden.Add(CampoCaptura.Metros);
        if (PuedeDescontar) orden.Add(CampoCaptura.Descuento);
        orden.Add(CampoCaptura.Agregar);
        var i = orden.IndexOf(actual);
        return i < 0 || i == orden.Count - 1 ? CampoCaptura.Agregar : orden[i + 1];
    }

    /// <summary>Busca el producto al salir del código. Devuelve false si no existe.</summary>
    public async Task<bool> BuscarProductoAsync()
    {
        var codigo = CodigoCaptura.Trim().ToUpperInvariant();
        if (codigo.Length == 0) return false;
        _producto = await _comercial.ProductoAsync(codigo, Cliente.ListaPrecios);
        if (_producto is null)
        {
            Avisar($"No existe el producto {codigo} en Comercial.", error: true);
            return false;
        }
        CodigoCaptura = _producto.Codigo;
        DescripcionCaptura = _producto.Nombre;
        (KilosHabilitado, MetrosHabilitado) = ConversionPiezas.CamposCaptura(_producto.KilosPorPieza, _producto.MetrosPorPieza);
        _recalculando = true;
        CantidadCaptura = 1; KilosCaptura = 0; MetrosCaptura = 0;
        _recalculando = false;
        Recalcular(CampoCantidad.Piezas);
        Mensaje = null;
        return true;
    }

    partial void OnCodigoCapturaChanged(string value)
    {
        var m = value.ToUpperInvariant();
        if (m != value) CodigoCaptura = m;
    }

    partial void OnCantidadCapturaChanged(decimal value) => Recalcular(CampoCantidad.Piezas);
    partial void OnKilosCapturaChanged(decimal value) => Recalcular(CampoCantidad.Kilos);
    partial void OnMetrosCapturaChanged(decimal value) => Recalcular(CampoCantidad.Metros);

    private void Recalcular(CampoCantidad origen)
    {
        if (_recalculando || _producto is null) return;
        var valor = origen switch { CampoCantidad.Kilos => KilosCaptura, CampoCantidad.Metros => MetrosCaptura, _ => CantidadCaptura };
        if (origen == CampoCantidad.Kilos && !KilosHabilitado || origen == CampoCantidad.Metros && !MetrosHabilitado) return;
        var r = ConversionPiezas.Recalcular(origen, valor, _producto.KilosPorPieza, _producto.MetrosPorPieza);
        _recalculando = true;
        try { CantidadCaptura = r.Piezas; KilosCaptura = r.Kilos; MetrosCaptura = r.Metros; }
        finally { _recalculando = false; }
    }

    [RelayCommand]
    public void AgregarPartida()
    {
        if (_producto is null) { Avisar("Captura primero un código de producto (F4).", error: true); return; }
        try
        {
            var p = new Partida(_producto.Codigo, _producto.Nombre, CantidadCaptura, _producto.Precio,
                _iva.Resolver(ivaProducto: _producto.TasaIvaPuntos))
            {
                Unidad = _producto.Unidad,
                EsServicio = _producto.EsServicio,
                CostoUnitario = _producto.CostoComercial,
                Kilos = KilosCaptura,
                Metros = MetrosCaptura,
            };
            Documento.AgregarPartida(p, Usuario);
            if (DescuentoCaptura > 0)
            {
                if (PuedeDescontar) Documento.AplicarDescuento(p, Porcentaje.DesdePuntos(DescuentoCaptura), Usuario, confirmaBajoCosto: true);
                else Documento.SolicitarDescuento(p, Porcentaje.DesdePuntos(DescuentoCaptura), Usuario);
            }
            Refrescar();
            LimpiarCaptura();
        }
        catch (ReglaNegocioException ex) { Avisar(ex.Message, error: true); }
    }

    [RelayCommand]
    public void QuitarPartida()
    {
        if (PartidaSeleccionada is null) return;
        try { Documento.QuitarPartida(PartidaSeleccionada.Partida, Usuario); Refrescar(); }
        catch (ReglaNegocioException ex) { Avisar(ex.Message, error: true); }
    }

    [RelayCommand]
    public void Nuevo()
    {
        Documento = new Documento(Tipo, Credito, Cliente.Codigo, Caja);
        LimpiarCaptura();
        Refrescar();
        Avisar("Documento nuevo.");
    }

    [RelayCommand]
    public async Task GuardarAsync()
    {
        if (_guardar is null) return;
        try
        {
            Documento.Guardar(Usuario);
            await _guardar(Documento);
            Refrescar();
            Avisar($"Guardado con folio {Documento.Folio}.");
        }
        catch (ReglaNegocioException ex) { Avisar(ex.Message, error: true); }
    }

    [RelayCommand]
    public void CambiarTema(TemaPV tema)
    {
        Tema = tema;
        Temas.Aplicar(tema);
    }

    public void LimpiarCaptura()
    {
        _producto = null;
        _recalculando = true;
        CodigoCaptura = ""; DescripcionCaptura = "";
        CantidadCaptura = 0; KilosCaptura = 0; MetrosCaptura = 0; DescuentoCaptura = 0;
        KilosHabilitado = MetrosHabilitado = false;
        _recalculando = false;
    }

    private void Avisar(string texto, bool error = false) { Mensaje = texto; MensajeEsError = error; }

    private void Refrescar()
    {
        Partidas.Clear();
        var n = 1;
        foreach (var p in Documento.Partidas) Partidas.Add(new PartidaFila(n++, p));
        foreach (var nombre in new[] { nameof(Importe), nameof(Descuento), nameof(Subtotal), nameof(Iva), nameof(Total),
                     nameof(PesoTotal), nameof(NumPartidas), nameof(Estado), nameof(FolioTexto) })
            OnPropertyChanged(nombre);
    }
}
