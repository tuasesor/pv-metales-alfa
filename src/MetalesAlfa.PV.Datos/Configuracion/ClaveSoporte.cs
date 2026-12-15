using System.Security.Cryptography;
using System.Text;

namespace MetalesAlfa.PV.Datos.Configuracion;

/// <summary>
/// Clave de soporte para abrir la configuración de la caja sin un Administrador (por ejemplo, si la conexión se descompuso).
/// Solo se guarda su hash PBKDF2-SHA256, nunca la clave. La clave inicial la entrega Del Ángel Tecnologías;
/// el primer Administrador que entre puede cambiarla. Si nadie la recuerda: borrar caja.json.
/// </summary>
public static class ClaveSoporte
{
    /// <summary>Hash de la clave de soporte inicial (la clave en sí no está en el código).</summary>
    public const string HashPorOmision = "pbkdf2-sha256$100000$T84Ga2GZ8AfL17bx9v6l9g==$leJDgOODOQo5TJl5WSI7JQidTJJuY5T8pC/EmIjJPO8=";

    private const int Iteraciones = 100_000;
    public const int LongitudMinima = 10;

    public static string Crear(string clave)
    {
        var sal = RandomNumberGenerator.GetBytes(16);
        var h = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(clave), sal, Iteraciones, HashAlgorithmName.SHA256, 32);
        return $"pbkdf2-sha256${Iteraciones}${Convert.ToBase64String(sal)}${Convert.ToBase64String(h)}";
    }

    public static bool Verificar(string? clave, string? hash)
    {
        if (string.IsNullOrEmpty(clave) || string.IsNullOrWhiteSpace(hash)) return false;
        var p = hash.Split('$');
        if (p.Length != 4 || p[0] != "pbkdf2-sha256" || !int.TryParse(p[1], out var it)) return false;
        try
        {
            var sal = Convert.FromBase64String(p[2]);
            var esperado = Convert.FromBase64String(p[3]);
            var h = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(clave), sal, it, HashAlgorithmName.SHA256, esperado.Length);
            return CryptographicOperations.FixedTimeEquals(h, esperado);
        }
        catch (FormatException) { return false; }
    }

    public static bool EsPorOmision(string? hash) => string.IsNullOrWhiteSpace(hash) || hash == HashPorOmision;

    /// <summary>Regresa el motivo si la clave nueva no sirve; null si está bien.</summary>
    public static string? Revisar(string nueva, string confirmacion)
    {
        if (nueva.Length < LongitudMinima) return $"La clave debe tener al menos {LongitudMinima} caracteres.";
        if (!nueva.Any(char.IsLetter) || !nueva.Any(char.IsDigit)) return "La clave debe tener letras y números.";
        if (nueva != confirmacion) return "La confirmación no coincide.";
        return null;
    }
}
