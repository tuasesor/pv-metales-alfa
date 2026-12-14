using System.Runtime.InteropServices;
using System.Text;

namespace MetalesAlfa.PV.Comercial.Nativo;

// Declaraciones del SDK de CONTPAQi Comercial (MGWServicios.dll, 32 bits, igual en versiones 10 a 13).
// Tomadas de SDKManager.vb de la v3 con estas correcciones:
//  * H8: en VB «Long» es de 64 bits. El SDK usa int de 32 bits: fAltaDocumento(ByRef Long) funcionaba de casualidad
//    y fBuscaDireccionDocumento(ByVal Long) desbalancea la pila en x86. Aquí todo es int.
//  * Cadenas ANSI y convención stdcall, como el SDK.

internal static class K
{
    public const int LongCodigo = 30 + 1;
    public const int LongNumSerie = 11 + 1;
    public const int LongFecha = 23 + 1;
    public const int LongReferencia = 20 + 1;
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi, Pack = 4)]
internal struct TDocumento
{
    public double aFolio;
    public int aNumMoneda;
    public double aTipoCambio;
    public double aImporte;
    public double aDescuentoDoc1;
    public double aDescuentoDoc2;
    public int aSistemaOrigen;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = K.LongCodigo)] public string aCodConcepto;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = K.LongNumSerie)] public string aSerie;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = K.LongFecha)] public string aFecha;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = K.LongCodigo)] public string aCodigoCteProv;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = K.LongCodigo)] public string aCodigoAgente;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = K.LongReferencia)] public string aReferencia;
    public int aAfecta;
    public double aGasto1;
    public double aGasto2;
    public double aGasto3;
}

[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi, Pack = 4)]
internal struct TMovimientoConDescuentos
{
    public int aConsecutivo;
    public double aUnidades;
    public double aPrecio;
    public double aCosto;
    public double aPorcDescto1;
    public double aImporteDescto1;
    public double aPorcDescto2;
    public double aImporteDescto2;
    public double aPorcDescto3;
    public double aImporteDescto3;
    public double aPorcDescto4;
    public double aImporteDescto4;
    public double aPorcDescto5;
    public double aImporteDescto5;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = K.LongCodigo)] public string aCodProdSer;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = K.LongCodigo)] public string aCodAlmacen;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = K.LongReferencia)] public string aReferencia;
    [MarshalAs(UnmanagedType.ByValTStr, SizeConst = K.LongCodigo)] public string aCodClasificacion;
}

internal static class Mgw
{
    private const string Dll = "MGWServicios.dll";
    private const CallingConvention Cc = CallingConvention.StdCall;
    private const CharSet Cs = CharSet.Ansi;

    [DllImport("kernel32.dll", CharSet = CharSet.Ansi, EntryPoint = "SetCurrentDirectoryA")]
    public static extern int SetCurrentDirectory(string ruta);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "SetDllDirectoryW")]
    public static extern bool SetDllDirectory(string ruta);

    [DllImport(Dll, CallingConvention = Cc, CharSet = Cs)] public static extern void fInicioSesionSDK(string usuario, string contrasena);
    [DllImport(Dll, CallingConvention = Cc, CharSet = Cs)] public static extern int fSetNombrePAQ(string nombrePaq);
    [DllImport(Dll, CallingConvention = Cc, CharSet = Cs)] public static extern void fTerminaSDK();
    [DllImport(Dll, CallingConvention = Cc, CharSet = Cs)] public static extern void fError(int numError, StringBuilder mensaje, int largo);
    [DllImport(Dll, CallingConvention = Cc, CharSet = Cs)] public static extern int fAbreEmpresa(string ruta);
    [DllImport(Dll, CallingConvention = Cc, CharSet = Cs)] public static extern void fCierraEmpresa();

    [DllImport(Dll, CallingConvention = Cc, CharSet = Cs)] public static extern int fAltaDocumento(ref int idDocumento, ref TDocumento documento);
    [DllImport(Dll, CallingConvention = Cc, CharSet = Cs)] public static extern int fAltaMovimientoCDesct(int idDocumento, ref int idMovimiento, ref TMovimientoConDescuentos movimiento);
    [DllImport(Dll, CallingConvention = Cc, CharSet = Cs)] public static extern int fBuscarIdDocumento(int idDocumento);
    [DllImport(Dll, CallingConvention = Cc, CharSet = Cs)] public static extern int fBuscarIdMovimiento(int idMovimiento);
    [DllImport(Dll, CallingConvention = Cc, CharSet = Cs)] public static extern int fBuscarDocumento(string codConcepto, string serie, string folio);
    [DllImport(Dll, CallingConvention = Cc, CharSet = Cs)] public static extern int fEditarDocumento();
    [DllImport(Dll, CallingConvention = Cc, CharSet = Cs)] public static extern int fSetDatoDocumento(string campo, string valor);
    [DllImport(Dll, CallingConvention = Cc, CharSet = Cs)] public static extern int fLeeDatoDocumento(string campo, StringBuilder valor, int largo);
    [DllImport(Dll, CallingConvention = Cc, CharSet = Cs)] public static extern int fGuardaDocumento();
    [DllImport(Dll, CallingConvention = Cc, CharSet = Cs)] public static extern int fDesbloqueaDocumento();
    [DllImport(Dll, CallingConvention = Cc, CharSet = Cs)] public static extern int fBorraDocumento();
    [DllImport(Dll, CallingConvention = Cc, CharSet = Cs)] public static extern int fCancelaDocumento();
    [DllImport(Dll, CallingConvention = Cc, CharSet = Cs)] public static extern int fEditarMovimiento();
    [DllImport(Dll, CallingConvention = Cc, CharSet = Cs)] public static extern int fSetDatoMovimiento(string campo, string valor);
    [DllImport(Dll, CallingConvention = Cc, CharSet = Cs)] public static extern int fGuardaMovimiento();

    [DllImport(Dll, CallingConvention = Cc, CharSet = Cs)] public static extern void fInsertaDireccion();
    [DllImport(Dll, CallingConvention = Cc, CharSet = Cs)] public static extern int fSetDatoDireccion(string campo, string valor);
    [DllImport(Dll, CallingConvention = Cc, CharSet = Cs)] public static extern int fGuardaDireccion();

    [DllImport(Dll, CallingConvention = Cc, CharSet = Cs)] public static extern int fBuscaCteProv(string codigo);
    [DllImport(Dll, CallingConvention = Cc, CharSet = Cs)] public static extern int fEditaCteProv();
    [DllImport(Dll, CallingConvention = Cc, CharSet = Cs)] public static extern int fSetDatoCteProv(string campo, string valor);
    [DllImport(Dll, CallingConvention = Cc, CharSet = Cs)] public static extern int fGuardaCteProv();

    [DllImport(Dll, CallingConvention = Cc, CharSet = Cs)]
    public static extern int fRegresaExistencia(string codigoProducto, string codigoAlmacen, string anio, string mes, string dia, ref double existencia);
}
