using MetalesAlfa.PV.Dominio.Comun;
using MetalesAlfa.PV.Dominio.Seguridad;

namespace MetalesAlfa.PV.Dominio.Documentos;

public sealed record EventoDocumento(DateTime Fecha, int IdUsuario, string Equipo, string Descripcion);

/// <summary>Ticket del POS (cotización, remisión o factura) con su flujo de estados y bitácora.</summary>
public sealed class Documento
{
    private readonly List<Partida> _partidas = [];
    private readonly List<EventoDocumento> _bitacora = [];

    public Documento(TipoDocumento tipo, bool credito, string codigoCliente, string caja)
    {
        if (string.IsNullOrWhiteSpace(codigoCliente)) throw new ReglaNegocioException("Falta el cliente.");
        Tipo = tipo;
        Credito = credito;
        CodigoCliente = codigoCliente.Trim().ToUpperInvariant();
        Caja = caja;
    }

    /// <summary>Solo para la capa de datos al leer de la base.</summary>
    public static Documento Restaurar(long folio, TipoDocumento tipo, bool credito, string codigoCliente, string caja,
        EstadoDocumento estado, MotivoRevision motivos, string? notaCaja, string? comentarioSupervisor,
        string? errorExportacion, string? documentoComercial, IEnumerable<Partida> partidas)
    {
        var d = new Documento(tipo, credito, codigoCliente, caja)
        {
            Folio = folio,
            Estado = estado,
            MotivosPendientes = motivos,
            NotaCaja = notaCaja,
            ComentarioSupervisor = comentarioSupervisor,
            ErrorExportacion = errorExportacion,
            DocumentoComercial = documentoComercial
        };
        d._partidas.AddRange(partidas);
        return d;
    }

    /// <summary>Eventos aún no guardados en pv_DocumentosLog; la capa de datos los vacía al guardar.</summary>
    public IReadOnlyList<EventoDocumento> EventosPendientes() => _bitacora.Skip(_eventosGuardados).ToList();

    /// <summary>Se llama solo después de confirmar la transacción.</summary>
    public void MarcarEventosGuardados() => _eventosGuardados = _bitacora.Count;

    private int _eventosGuardados;

    public long Folio { get; private set; }
    public TipoDocumento Tipo { get; private set; }
    public bool Credito { get; }
    public string CodigoCliente { get; }
    public string Caja { get; }
    public EstadoDocumento Estado { get; private set; } = EstadoDocumento.Borrador;
    public MotivoRevision MotivosPendientes { get; private set; }
    public string? NotaCaja { get; private set; }
    public string? ComentarioSupervisor { get; private set; }
    public string? ErrorExportacion { get; private set; }
    /// <summary>Folio de Comercial cuando se exporta (serie + folio).</summary>
    public string? DocumentoComercial { get; private set; }

    public IReadOnlyList<Partida> Partidas => _partidas;
    public IReadOnlyList<EventoDocumento> Bitacora => _bitacora;

    public decimal Importe => _partidas.Sum(p => p.Importe);
    public decimal Descuento => _partidas.Sum(p => p.MontoDescuento);
    public decimal Subtotal => _partidas.Sum(p => p.Subtotal);
    public decimal Iva => _partidas.Sum(p => p.Iva);
    public decimal Total => Subtotal + Iva;
    public decimal Kilos => _partidas.Sum(p => p.Kilos);

    /// <summary>
    /// Referencia que se manda a Comercial (máx. 20 caracteres, tDocumento.aReferencia).
    /// Sirve para no duplicar: antes de reintentar se busca por esta referencia (hallazgo H1).
    /// </summary>
    public string ReferenciaComercial =>
        Folio > 0 ? $"PV4-{Folio}" : throw new ReglaNegocioException("El documento no tiene folio: guárdalo antes de exportar.");

    public void AsignarFolio(long folio)
    {
        if (Folio != 0) throw new ReglaNegocioException("El documento ya tiene folio.");
        if (folio <= 0) throw new ArgumentOutOfRangeException(nameof(folio));
        Folio = folio;
    }

    // ---------- Captura ----------

    public bool EsEditable => Estado is EstadoDocumento.Borrador or EstadoDocumento.DevueltoACaja or EstadoDocumento.EnRevision;

    public void AgregarPartida(Partida partida, UsuarioPV usuario)
    {
        ExigirEditable(usuario);
        _partidas.Add(partida);
    }

    public void QuitarPartida(Partida partida, UsuarioPV usuario)
    {
        ExigirEditable(usuario);
        _partidas.Remove(partida);
    }

    public void CambiarTipo(TipoDocumento tipo, UsuarioPV usuario)
    {
        ExigirEditable(usuario);
        Tipo = tipo;
    }

    /// <summary>El cajero no aplica descuento: lo solicita y el documento queda pendiente de revisión.</summary>
    public void SolicitarDescuento(Partida partida, Porcentaje descuento, UsuarioPV usuario)
    {
        ExigirEditable(usuario);
        ExigirPartida(partida);
        partida.SolicitarDescuento(descuento);
        if (usuario.Puede(Accion.AplicarDescuento))
            partida.AplicarDescuento(descuento);
        else if (descuento.Fraccion > 0m)
            MotivosPendientes |= MotivoRevision.Descuento;
    }

    /// <summary>Descuento autorizado por supervisor/administrador. Si queda bajo costo hay que confirmarlo.</summary>
    public void AplicarDescuento(Partida partida, Porcentaje descuento, UsuarioPV usuario, bool confirmaBajoCosto = false)
    {
        PoliticaPermisos.Exigir(usuario, Accion.AplicarDescuento);
        ExigirEditable(usuario);
        ExigirPartida(partida);
        if (Autorizacion.AnalisisDescuento.QuedaBajoCosto(partida, descuento))
        {
            PoliticaPermisos.Exigir(usuario, Accion.PasarDelCosto);
            if (!confirmaBajoCosto)
                throw new ReglaNegocioException($"{partida.Codigo}: con {descuento} el precio queda por debajo del costo. Confirma para continuar.");
        }
        partida.AplicarDescuento(descuento);
        Registrar(usuario, $"Descuento {partida.Codigo}: {descuento}");
    }

    public void MarcarCreditoExcedido() => MotivosPendientes |= MotivoRevision.CreditoExcedido;

    // ---------- Flujo de estados (sección 17) ----------

    public void EnviarARevision(UsuarioPV usuario, string? nota)
    {
        PoliticaPermisos.Exigir(usuario, Accion.EnviarARevision);
        CambiarEstado(usuario, [EstadoDocumento.Borrador, EstadoDocumento.DevueltoACaja], EstadoDocumento.EnRevision, $"Enviado a revisión. {nota}".Trim());
        NotaCaja = nota;
    }

    /// <summary>El supervisor autoriza lo pendiente y lo regresa a la caja que lo capturó.</summary>
    public void AutorizarYDevolver(UsuarioPV supervisor, string? comentario)
    {
        PoliticaPermisos.Exigir(supervisor, Accion.Autorizar);
        CambiarEstado(supervisor, [EstadoDocumento.EnRevision], EstadoDocumento.DevueltoACaja, $"Autorizado y devuelto a caja. {comentario}".Trim());
        MotivosPendientes = MotivoRevision.Ninguno;
        ComentarioSupervisor = comentario;
    }

    /// <summary>Rechazar: vuelve a la caja sin descuentos.</summary>
    public void Rechazar(UsuarioPV supervisor, string comentario)
    {
        PoliticaPermisos.Exigir(supervisor, Accion.Autorizar);
        foreach (var p in _partidas) p.AplicarDescuento(Porcentaje.Cero);
        CambiarEstado(supervisor, [EstadoDocumento.EnRevision], EstadoDocumento.DevueltoACaja, $"Rechazado: {comentario}");
        MotivosPendientes = MotivoRevision.Ninguno;
        ComentarioSupervisor = comentario;
    }

    public void Guardar(UsuarioPV usuario)
    {
        PoliticaPermisos.Exigir(usuario, Accion.Guardar);
        if (_partidas.Count == 0) throw new ReglaNegocioException("El documento no tiene partidas.");
        if (Estado == EstadoDocumento.EnRevision)
        {
            // El supervisor lo termina él mismo.
            PoliticaPermisos.Exigir(usuario, Accion.Autorizar);
            MotivosPendientes = MotivoRevision.Ninguno;
        }
        if (MotivosPendientes != MotivoRevision.Ninguno)
            throw new ReglaNegocioException($"Requiere autorización del supervisor ({MotivosPendientes}). Usa «Enviar a revisión».");
        CambiarEstado(usuario, [EstadoDocumento.Borrador, EstadoDocumento.DevueltoACaja, EstadoDocumento.EnRevision], EstadoDocumento.Guardado, "Guardado");
    }

    public void IniciarExportacion(UsuarioPV usuario)
    {
        PoliticaPermisos.Exigir(usuario, Accion.Exportar);
        _ = ReferenciaComercial;
        CambiarEstado(usuario, [EstadoDocumento.Guardado, EstadoDocumento.ErrorExportacion], EstadoDocumento.Exportando, "Exportando a Comercial");
        ErrorExportacion = null;
    }

    public void ConfirmarExportacion(UsuarioPV usuario, string documentoComercial)
    {
        CambiarEstado(usuario, [EstadoDocumento.Exportando], EstadoDocumento.Exportado, $"Exportado como {documentoComercial}");
        DocumentoComercial = documentoComercial;
    }

    public void FallarExportacion(UsuarioPV usuario, string error)
    {
        CambiarEstado(usuario, [EstadoDocumento.Exportando], EstadoDocumento.ErrorExportacion, $"Error al exportar: {error}");
        ErrorExportacion = error;
    }

    /// <summary>Si está exportado, la capa de servicio debe cancelar primero en Comercial (SDK) y luego llamar aquí.</summary>
    public void Cancelar(UsuarioPV usuario, string motivo, bool canceladoEnComercial)
    {
        PoliticaPermisos.Exigir(usuario, Accion.Cancelar);
        if (Estado == EstadoDocumento.Exportado && !canceladoEnComercial)
            throw new ReglaNegocioException("Primero se cancela en Comercial; después en el POS.");
        CambiarEstado(usuario,
            [EstadoDocumento.Borrador, EstadoDocumento.EnRevision, EstadoDocumento.DevueltoACaja, EstadoDocumento.Guardado, EstadoDocumento.ErrorExportacion, EstadoDocumento.Exportado],
            EstadoDocumento.Cancelado, $"Cancelado: {motivo}");
    }

    // ---------- Apoyo ----------

    private void ExigirEditable(UsuarioPV usuario)
    {
        PoliticaPermisos.Exigir(usuario, Accion.Capturar);
        if (!EsEditable) throw new ReglaNegocioException($"El documento está {Estado} y ya no se puede modificar.");
        if (Estado == EstadoDocumento.EnRevision && !usuario.Puede(Accion.Autorizar))
            throw new ReglaNegocioException("El documento está en revisión del supervisor.");
    }

    private void ExigirPartida(Partida partida)
    {
        if (!_partidas.Contains(partida)) throw new ReglaNegocioException("La partida no pertenece a este documento.");
    }

    private void CambiarEstado(UsuarioPV usuario, EstadoDocumento[] desde, EstadoDocumento hacia, string descripcion)
    {
        if (!desde.Contains(Estado))
            throw new ReglaNegocioException($"No se puede pasar de {Estado} a {hacia}.");
        Estado = hacia;
        Registrar(usuario, descripcion);
    }

    private void Registrar(UsuarioPV usuario, string descripcion) =>
        _bitacora.Add(new EventoDocumento(DateTime.Now, usuario.IdUsuarioComercial, Caja, descripcion));
}
