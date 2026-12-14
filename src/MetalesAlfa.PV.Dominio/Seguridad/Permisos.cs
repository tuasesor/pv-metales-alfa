namespace MetalesAlfa.PV.Dominio.Seguridad;

public enum Rol { Cajero = 0, Supervisor = 1, Administrador = 2 }

public enum Accion
{
    Capturar,
    EnviarARevision,
    Guardar,
    Exportar,
    AplicarDescuento,
    PasarDelCosto,
    AutorizarCredito,
    Autorizar,
    VerBandejaAutorizacion,
    VerHistorialDeTodasLasCajas,
    Cancelar,
    Configurar
}

/// <summary>Usuario del POS = usuario de Comercial + rol y agente asignados en la configuración.</summary>
public sealed record UsuarioPV(int IdUsuarioComercial, string Nombre, Rol Rol, string CodigoAgente)
{
    /// <summary>El usuario SUPERVISOR siempre existe en Comercial y entra como Administrador.</summary>
    public const string UsuarioSupervisorComercial = "SUPERVISOR";

    public static Rol RolPorOmision(string nombreUsuario, Rol? rolConfigurado) =>
        string.Equals(nombreUsuario?.Trim(), UsuarioSupervisorComercial, StringComparison.OrdinalIgnoreCase)
            ? Rol.Administrador
            : rolConfigurado ?? Rol.Cajero;

    public bool Puede(Accion accion) => PoliticaPermisos.Puede(Rol, accion);
}

/// <summary>Matriz de la sección 17 del análisis.</summary>
public static class PoliticaPermisos
{
    private static readonly HashSet<Accion> Cajero =
    [
        Accion.Capturar, Accion.EnviarARevision, Accion.Guardar, Accion.Exportar
    ];

    public static bool Puede(Rol rol, Accion accion) => rol switch
    {
        Rol.Administrador => true,
        Rol.Supervisor => accion != Accion.Configurar,
        Rol.Cajero => Cajero.Contains(accion),
        _ => false
    };

    public static void Exigir(UsuarioPV usuario, Accion accion)
    {
        if (!usuario.Puede(accion))
            throw new Comun.ReglaNegocioException($"El rol {usuario.Rol} no tiene permiso para: {accion}.");
    }
}
