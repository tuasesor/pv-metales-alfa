using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace MetalesAlfa.PV.Dominio.Domicilios;

public sealed record Direccion(
    string Calle,
    string NumeroExterior,
    string NumeroInterior,
    string Colonia,
    string CodigoPostal,
    string Municipio,
    string Ciudad,
    string Estado,
    string Pais = "MÉXICO")
{
    public string Llave => NormalizadorDireccion.Llave(this);

    /// <summary>Búsqueda de Google Maps; no requiere clave de API.</summary>
    public string LigaGoogleMaps =>
        "https://www.google.com/maps/search/?api=1&query=" + Uri.EscapeDataString(
            string.Join(", ", new[] { $"{Calle} {NumeroExterior}".Trim(), Colonia, CodigoPostal, Ciudad, Estado, Pais }
                .Where(s => !string.IsNullOrWhiteSpace(s))));
}

/// <summary>Datos de envío del documento, como se usan en Metales Alfa (sección 18).</summary>
public sealed record DatosEnvio(string Recibe, string Telefono, string Referencias, decimal PesoKg, string? Ubicacion)
{
    /// <summary>Las referencias van al campo «Cuenta Mensajería» de Comercial (60 caracteres).</summary>
    public const int LargoMaximoReferencias = 60;

    public static DatosEnvio Crear(string recibe, string telefono, string referencias, decimal pesoKg, string? ubicacion = null)
    {
        referencias = (referencias ?? "").Trim().ToUpperInvariant();
        if (referencias.Length > LargoMaximoReferencias)
            throw new Comun.ReglaNegocioException($"Las referencias de entrega admiten {LargoMaximoReferencias} caracteres (llevas {referencias.Length}).");
        return new DatosEnvio((recibe ?? "").Trim().ToUpperInvariant(), (telefono ?? "").Trim(), referencias, pesoKg, ubicacion?.Trim());
    }
}

/// <summary>Normaliza direcciones para detectar repetidas (sin acentos, mayúsculas, abreviaturas unificadas).</summary>
public static partial class NormalizadorDireccion
{
    private static readonly (Regex patron, string reemplazo)[] Abreviaturas =
    [
        (new Regex(@"\bAV(E|DA)?\b\.?", RegexOptions.Compiled), "AVENIDA"),
        (new Regex(@"\bBLVD?\b\.?", RegexOptions.Compiled), "BOULEVARD"),
        (new Regex(@"\bC\b\.?(?=\s)", RegexOptions.Compiled), "CALLE"),
        (new Regex(@"\bCARR?\b\.?", RegexOptions.Compiled), "CARRETERA"),
        (new Regex(@"\bCOL\b\.?", RegexOptions.Compiled), "COLONIA"),
        (new Regex(@"\bFRACC?\b\.?", RegexOptions.Compiled), "FRACCIONAMIENTO"),
        (new Regex(@"(\bNO\b\.?|\bNUM\b\.?|#)", RegexOptions.Compiled), " "),
    ];

    public static string Texto(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor)) return "";
        var sinAcentos = new StringBuilder();
        foreach (var c in valor.ToUpperInvariant().Normalize(NormalizationForm.FormD))
            if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark) sinAcentos.Append(c);
        var t = sinAcentos.ToString().Normalize(NormalizationForm.FormC);
        foreach (var (patron, reemplazo) in Abreviaturas) t = patron.Replace(t, reemplazo);
        t = Signos().Replace(t, " ");
        return Espacios().Replace(t, " ").Trim();
    }

    /// <summary>Llave para detectar la misma dirección: calle + núm. ext. + núm. int. + CP.</summary>
    public static string Llave(Direccion d) =>
        string.Join("|", Texto(d.Calle), Texto(d.NumeroExterior), Texto(d.NumeroInterior), Texto(d.CodigoPostal));

    /// <summary>Filtro en vivo: todas las palabras capturadas deben aparecer en la dirección o el teléfono.</summary>
    public static bool Coincide(Direccion d, string? telefono, string filtro)
    {
        var palabras = Texto(filtro).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (palabras.Length == 0) return true;
        var pajar = Texto($"{d.Calle} {d.NumeroExterior} {d.NumeroInterior} {d.Colonia} {d.CodigoPostal} {d.Ciudad} {telefono}");
        return palabras.All(p => pajar.Contains(p, StringComparison.Ordinal));
    }

    [GeneratedRegex(@"[^A-Z0-9Ñ ]")] private static partial Regex Signos();
    [GeneratedRegex(@"\s+")] private static partial Regex Espacios();
}
