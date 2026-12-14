using MetalesAlfa.PV.Dominio.Seguridad;

namespace MetalesAlfa.PV.Dominio.Pruebas;

internal static class Usuarios
{
    public static readonly UsuarioPV Cajero = new(5, "MARIA", Rol.Cajero, "05");
    public static readonly UsuarioPV Supervisor = new(3, "ROCIO", Rol.Supervisor, "03");
    public static readonly UsuarioPV Admin = new(1, "SUPERVISOR", Rol.Administrador, "01");
}
