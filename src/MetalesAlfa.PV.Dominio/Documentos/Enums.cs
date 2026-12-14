namespace MetalesAlfa.PV.Dominio.Documentos;

public enum TipoDocumento { Cotizacion = 0, Remision = 1, Factura = 2 }

public enum EstadoDocumento
{
    Borrador,
    EnRevision,
    DevueltoACaja,
    Guardado,
    Exportando,
    Exportado,
    ErrorExportacion,
    Cancelado
}

[Flags]
public enum MotivoRevision
{
    Ninguno = 0,
    Descuento = 1,
    CreditoExcedido = 2
}
