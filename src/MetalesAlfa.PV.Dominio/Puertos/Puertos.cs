using MetalesAlfa.PV.Dominio.Autorizacion;
using MetalesAlfa.PV.Dominio.Domicilios;

namespace MetalesAlfa.PV.Dominio.Puertos;

/// <summary>Datos de un cliente leídos de Comercial (solo lectura).</summary>
public sealed record ClienteComercial(
    int IdCliente, string Codigo, string RazonSocial, string Rfc, string CodigoPostal,
    int ListaPrecios, decimal LimiteCredito, bool PermiteCredito);

/// <summary>Precio y costo POR PIEZA. CostoComercial es solo informativo: el costo para autorizar sale del catálogo propio.</summary>
public sealed record ProductoComercial(
    int IdProducto, string Codigo, string Nombre, string Unidad, bool EsServicio,
    decimal Precio, decimal? TasaIvaPuntos, decimal? CostoComercial, decimal KilosPorPieza, decimal MetrosPorPieza);

public sealed record DocumentoComercialEncontrado(int IdDocumento, string Serie, decimal Folio, bool Cancelado);

public sealed record DireccionComercial(int TipoDireccion, Direccion Direccion, string? Telefono);

/// <summary>Consultas de solo lectura a la empresa de Comercial (SQL). Nunca escribe.</summary>
public interface IConsultaComercial
{
    Task<ClienteComercial?> ClienteAsync(string codigo, CancellationToken ct = default);
    Task<IReadOnlyList<ClienteComercial>> BuscarClientesAsync(string texto, int maximo = 50, CancellationToken ct = default);
    Task<ProductoComercial?> ProductoAsync(string codigo, int listaPrecios, CancellationToken ct = default);
    Task<CreditoCliente> CreditoAsync(int idCliente, CancellationToken ct = default);
    Task<IReadOnlyList<DireccionComercial>> DireccionesClienteAsync(int idCliente, CancellationToken ct = default);
    /// <summary>Para no duplicar al reintentar: busca por concepto + referencia PV4-folio.</summary>
    Task<DocumentoComercialEncontrado?> DocumentoPorReferenciaAsync(string codigoConcepto, string referencia, CancellationToken ct = default);
    /// <summary>Costo promedio actual de todos los productos activos (para la carga inicial del catálogo de costos).</summary>
    Task<IReadOnlyList<(string Codigo, string Nombre, decimal Costo)>> CostosActualesAsync(CancellationToken ct = default);
}
