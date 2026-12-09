using Asistencia.Datos.Entidades;
using Microsoft.AspNetCore.Identity;

namespace Asistencia.Web.Servicios;

/// <summary>Alta por consola del primer administrador (o restablecer su clave).</summary>
public static class CrearAdministrador
{
    public static async Task EjecutarAsync(IServiceProvider sp)
    {
        var roles = sp.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var perfil in Perfiles.Todos)
            if (!await roles.RoleExistsAsync(perfil))
                await roles.CreateAsync(new IdentityRole(perfil));

        var usuarios = sp.GetRequiredService<UserManager<Usuario>>();
        Console.Write("Usuario (por ejemplo admin): ");
        var nombre = Console.ReadLine()?.Trim();
        if (string.IsNullOrEmpty(nombre)) { Console.WriteLine("Cancelado."); return; }
        var clave = LeerClave("Clave (minimo 8 caracteres, con al menos un numero): ");

        var usuario = await usuarios.FindByNameAsync(nombre);
        IdentityResult r;
        if (usuario == null)
        {
            Console.Write("Nombre y apellido: ");
            usuario = new Usuario { UserName = nombre, NombreCompleto = Console.ReadLine()?.Trim() ?? nombre, CreadoEn = DateTime.UtcNow };
            r = await usuarios.CreateAsync(usuario, clave);
        }
        else
        {
            var token = await usuarios.GeneratePasswordResetTokenAsync(usuario);
            r = await usuarios.ResetPasswordAsync(usuario, token, clave);
            await usuarios.SetLockoutEndDateAsync(usuario, null);
        }
        if (!r.Succeeded) { Console.WriteLine("No se pudo: " + string.Join(" ", r.Errors.Select(e => e.Description))); return; }
        if (!await usuarios.IsInRoleAsync(usuario, Perfiles.Administrador))
            await usuarios.AddToRoleAsync(usuario, Perfiles.Administrador);
        Console.WriteLine($"Listo: '{nombre}' es Administrador.");
    }

    private static string LeerClave(string texto)
    {
        Console.Write(texto);
        if (Console.IsInputRedirected) return Console.ReadLine() ?? "";
        var b = new System.Text.StringBuilder();
        while (true)
        {
            var k = Console.ReadKey(true);
            if (k.Key == ConsoleKey.Enter) { Console.WriteLine(); return b.ToString(); }
            if (k.Key == ConsoleKey.Backspace && b.Length > 0) { b.Length--; continue; }
            if (!char.IsControl(k.KeyChar)) b.Append(k.KeyChar);
        }
    }
}
