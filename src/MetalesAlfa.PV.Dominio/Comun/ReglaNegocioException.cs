namespace MetalesAlfa.PV.Dominio.Comun;

/// <summary>Error de regla de negocio: el mensaje se muestra tal cual al usuario.</summary>
public sealed class ReglaNegocioException(string mensaje) : Exception(mensaje);
