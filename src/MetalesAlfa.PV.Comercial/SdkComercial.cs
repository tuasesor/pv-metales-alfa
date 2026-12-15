using System.Collections.Concurrent;
using System.Globalization;
using System.Runtime.Versioning;
using System.Text;
using MetalesAlfa.PV.Comercial.Nativo;
using MetalesAlfa.PV.Dominio.Domicilios;
using Microsoft.Win32;

namespace MetalesAlfa.PV.Comercial;

public sealed record EncabezadoSdk(string CodigoConcepto, string Serie, DateTime Fecha, string CodigoCliente, string CodigoAgente, string Referencia);

/// <summary>Descuento en PUNTOS (8 = 8 %), como lo pide el SDK.</summary>
public sealed record MovimientoSdk(int Consecutivo, string CodigoProducto, string CodigoAlmacen, decimal Unidades, decimal Precio,
    decimal PorcentajeDescuentoPuntos, decimal ImporteDescuento, string? TextoExtra1, decimal Kilos);

public sealed class ErrorSdkException(int codigo, string funcion, string mensaje)
    : Exception($"{funcion}: {mensaje} (código {codigo})")
{
    public int Codigo { get; } = codigo;
    public string Funcion { get; } = funcion;
    public string MensajeSdk { get; } = mensaje;
}

/// <summary>Todo lo que el POS le pide al SDK. La implementación real corre en un solo hilo; en pruebas se usa un falso.</summary>
public interface ISdkComercial
{
    Task IniciarSesionAsync(string usuario, string contrasena, string rutaEmpresa);
    Task<int> AltaDocumentoAsync(EncabezadoSdk encabezado);
    Task AltaMovimientoAsync(int idDocumento, MovimientoSdk movimiento);
    Task FijarDatosDocumentoAsync(int idDocumento, IReadOnlyDictionary<string, string> datos);
    Task AltaDireccionEnvioDocumentoAsync(int idDocumento, Direccion direccion, string? telefono);
    Task AltaDireccionEnvioClienteAsync(int idCliente, Direccion direccion, string? telefono);
    Task<(string Serie, int Folio)> SerieFolioAsync(int idDocumento);
    Task BorrarDocumentoAsync(int idDocumento);
    Task CancelarAsync(string codigoConcepto, string serie, int folio);
    Task CambiarLimiteCreditoAsync(string codigoCliente, decimal nuevoLimite);
    Task<decimal> ExistenciaAsync(string codigoProducto, string codigoAlmacen, DateTime fecha);
}

/// <summary>
/// SDK real. MGWServicios.dll no es seguro entre hilos: todas las llamadas se encolan en un hilo dedicado.
/// Requiere proceso de 32 bits (PlatformTarget x86).
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class SdkComercial : ISdkComercial, IDisposable
{
    private const string LlaveRegistro = @"SOFTWARE\Computación en Acción, SA CV\CONTPAQ I COMERCIAL";
    private const string NombrePaq = "CONTPAQ I COMERCIAL";
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private readonly BlockingCollection<Action> _cola = new();
    private readonly Thread _hilo;
    private bool _sesion;

    public SdkComercial()
    {
        if (Environment.Is64BitProcess)
            throw new PlatformNotSupportedException("El SDK de Comercial es de 32 bits: compila la aplicación como x86.");
        _hilo = new Thread(() => { foreach (var a in _cola.GetConsumingEnumerable()) a(); })
        { IsBackground = true, Name = "SDK Comercial" };
        _hilo.SetApartmentState(ApartmentState.STA);
        _hilo.Start();
    }

    private Task<T> En<T>(Func<T> f)
    {
        var tcs = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _cola.Add(() => { try { tcs.SetResult(f()); } catch (Exception ex) { tcs.SetException(ex); } });
        return tcs.Task;
    }

    private Task En(Action a) => En(() => { a(); return 0; });

    private static string Mensaje(int error)
    {
        var sb = new StringBuilder(512);
        Mgw.fError(error, sb, 512);
        return sb.ToString().Trim();
    }

    private static void Ok(int error, string funcion)
    {
        if (error != 0) throw new ErrorSdkException(error, funcion, Mensaje(error));
    }

    private static string D(decimal v) => v.ToString(Inv);

    public Task IniciarSesionAsync(string usuario, string contrasena, string rutaEmpresa) => En(() =>
    {
        using var llave = Registry.LocalMachine.OpenSubKey(LlaveRegistro)
                          ?? throw new InvalidOperationException("CONTPAQi Comercial no está instalado en esta computadora.");
        var binarios = llave.GetValue("DIRECTORIOBASE") as string
                       ?? throw new InvalidOperationException("No se encontró DIRECTORIOBASE de Comercial en el registro.");
        if (string.IsNullOrWhiteSpace(rutaEmpresa))
            throw new InvalidOperationException("Falta la ruta de la empresa de Comercial en la configuración de la caja.");
        // Nunca abrir la empresa predeterminada de Comercial: dañaría la base default.
        if (rutaEmpresa.Contains("predeterminada", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("La empresa predeterminada de Comercial no se puede abrir desde el POS.");
        Mgw.SetCurrentDirectory(binarios);
        Mgw.SetDllDirectory(binarios);
        if (_sesion)
        {
            // Reintento o cambio de usuario: cerrar la sesión anterior antes de validar otra vez.
            Mgw.fCierraEmpresa();
            Mgw.fTerminaSDK();
            _sesion = false;
        }
        // Como la v3: fInicioSesionSDK no regresa código; la validación del usuario la hace fSetNombrePAQ.
        Mgw.fInicioSesionSDK(usuario, contrasena);
        var error = Mgw.fSetNombrePAQ(NombrePaq);
        if (error != 0)
        {
            var msg = Mensaje(error);
            Mgw.fTerminaSDK();
            throw new ErrorSdkException(error, "fSetNombrePAQ", msg);
        }
        _sesion = true;
        Ok(Mgw.fAbreEmpresa(rutaEmpresa), "fAbreEmpresa");
    });

    public Task<int> AltaDocumentoAsync(EncabezadoSdk e) => En(() =>
    {
        var doc = new TDocumento
        {
            aCodConcepto = e.CodigoConcepto, aSerie = e.Serie, aFecha = e.Fecha.ToString("MM/dd/yyyy", Inv),
            aCodigoCteProv = e.CodigoCliente, aCodigoAgente = e.CodigoAgente, aReferencia = e.Referencia,
            aNumMoneda = 1, aTipoCambio = 1, aSistemaOrigen = 255, aAfecta = 1
        };
        var id = 0;
        Ok(Mgw.fAltaDocumento(ref id, ref doc), "fAltaDocumento");
        return id;
    });

    public Task AltaMovimientoAsync(int idDocumento, MovimientoSdk m) => En(() =>
    {
        var mov = new TMovimientoConDescuentos
        {
            aConsecutivo = m.Consecutivo, aCodProdSer = m.CodigoProducto, aCodAlmacen = m.CodigoAlmacen,
            aUnidades = (double)m.Unidades, aPrecio = (double)m.Precio,
            aPorcDescto1 = (double)m.PorcentajeDescuentoPuntos, aImporteDescto1 = (double)m.ImporteDescuento,
            aReferencia = "PV4"
        };
        var idMov = 0;
        Ok(Mgw.fAltaMovimientoCDesct(idDocumento, ref idMov, ref mov), "fAltaMovimientoCDesct");
        if (string.IsNullOrWhiteSpace(m.TextoExtra1) && m.Kilos <= 0m) return;
        Ok(Mgw.fBuscarIdMovimiento(idMov), "fBuscarIdMovimiento");
        Ok(Mgw.fEditarMovimiento(), "fEditarMovimiento");
        if (!string.IsNullOrWhiteSpace(m.TextoExtra1)) Ok(Mgw.fSetDatoMovimiento("CTEXTOEXTRA1", m.TextoExtra1), "CTEXTOEXTRA1");
        if (m.Kilos > 0m) Ok(Mgw.fSetDatoMovimiento("CIMPORTEEXTRA1", D(m.Kilos)), "CIMPORTEEXTRA1");
        Ok(Mgw.fGuardaMovimiento(), "fGuardaMovimiento");
    });

    public Task FijarDatosDocumentoAsync(int idDocumento, IReadOnlyDictionary<string, string> datos) => En(() =>
    {
        Ok(Mgw.fBuscarIdDocumento(idDocumento), "fBuscarIdDocumento");
        try
        {
            Ok(Mgw.fEditarDocumento(), "fEditarDocumento");
            foreach (var (campo, valor) in datos) Ok(Mgw.fSetDatoDocumento(campo, valor), campo);
            Ok(Mgw.fGuardaDocumento(), "fGuardaDocumento");
        }
        finally { Mgw.fDesbloqueaDocumento(); }
    });

    public Task AltaDireccionEnvioDocumentoAsync(int idDocumento, Direccion d, string? telefono) =>
        En(() => AltaDireccion(idDocumento, tipoCatalogo: 3, d, telefono));

    public Task AltaDireccionEnvioClienteAsync(int idCliente, Direccion d, string? telefono) =>
        En(() => AltaDireccion(idCliente, tipoCatalogo: 1, d, telefono));

    /// <summary>tipoCatalogo: 1 = cliente/proveedor, 3 = documento. Tipo de dirección 1 = envío.</summary>
    private static void AltaDireccion(int idCatalogo, int tipoCatalogo, Direccion d, string? telefono)
    {
        Mgw.fInsertaDireccion();
        void S(string campo, string? v) => Ok(Mgw.fSetDatoDireccion(campo, (v ?? "").Trim().ToUpperInvariant()), campo);
        S("CIDCATALOGO", idCatalogo.ToString(Inv));
        S("CTIPOCATALOGO", tipoCatalogo.ToString(Inv));
        S("CTIPODIRECCION", "1");
        S("CNOMBRECALLE", d.Calle);
        S("CNUMEROEXTERIOR", d.NumeroExterior);
        S("CNUMEROINTERIOR", d.NumeroInterior);
        S("CCOLONIA", d.Colonia);
        S("CCODIGOPOSTAL", d.CodigoPostal);
        S("CMUNICIPIO", d.Municipio);
        S("CCIUDAD", d.Ciudad);
        S("CESTADO", d.Estado);
        S("CPAIS", d.Pais);
        S("CTELEFONO1", telefono);
        Ok(Mgw.fGuardaDireccion(), "fGuardaDireccion");
    }

    public Task<(string Serie, int Folio)> SerieFolioAsync(int idDocumento) => En(() =>
    {
        Ok(Mgw.fBuscarIdDocumento(idDocumento), "fBuscarIdDocumento");
        var serie = new StringBuilder(32);
        var folio = new StringBuilder(32);
        Ok(Mgw.fLeeDatoDocumento("CSERIEDOCUMENTO", serie, 32), "CSERIEDOCUMENTO");
        Ok(Mgw.fLeeDatoDocumento("CFOLIO", folio, 32), "CFOLIO");
        return (serie.ToString().Trim(), (int)double.Parse(folio.ToString(), Inv));
    });

    public Task BorrarDocumentoAsync(int idDocumento) => En(() =>
    {
        Ok(Mgw.fBuscarIdDocumento(idDocumento), "fBuscarIdDocumento");
        Ok(Mgw.fBorraDocumento(), "fBorraDocumento");
    });

    public Task CancelarAsync(string codigoConcepto, string serie, int folio) => En(() =>
    {
        Ok(Mgw.fBuscarDocumento(codigoConcepto, serie, folio.ToString(Inv)), "fBuscarDocumento");
        Ok(Mgw.fCancelaDocumento(), "fCancelaDocumento");
    });

    public Task CambiarLimiteCreditoAsync(string codigoCliente, decimal nuevoLimite) => En(() =>
    {
        Ok(Mgw.fBuscaCteProv(codigoCliente), "fBuscaCteProv");
        Ok(Mgw.fEditaCteProv(), "fEditaCteProv");
        Ok(Mgw.fSetDatoCteProv("CLIMITECREDITOCLIENTE", D(nuevoLimite)), "CLIMITECREDITOCLIENTE");
        Ok(Mgw.fGuardaCteProv(), "fGuardaCteProv");
    });

    public Task<decimal> ExistenciaAsync(string codigoProducto, string codigoAlmacen, DateTime fecha) => En(() =>
    {
        double existencia = 0;
        Ok(Mgw.fRegresaExistencia(codigoProducto, codigoAlmacen, fecha.ToString("yyyy", Inv), fecha.ToString("MM", Inv),
            fecha.ToString("dd", Inv), ref existencia), "fRegresaExistencia");
        return (decimal)existencia;
    });

    public void Dispose()
    {
        if (_sesion)
            En(() => { Mgw.fCierraEmpresa(); Mgw.fTerminaSDK(); }).Wait(TimeSpan.FromSeconds(10));
        _cola.CompleteAdding();
        _hilo.Join(TimeSpan.FromSeconds(5));
        _cola.Dispose();
    }
}
