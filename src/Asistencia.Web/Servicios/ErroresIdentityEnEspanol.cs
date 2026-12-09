using Microsoft.AspNetCore.Identity;

namespace Asistencia.Web.Servicios;

public sealed class ErroresIdentityEnEspanol : IdentityErrorDescriber
{
    public override IdentityError PasswordTooShort(int length) => new() { Code = nameof(PasswordTooShort), Description = $"La clave debe tener al menos {length} caracteres." };
    public override IdentityError PasswordRequiresDigit() => new() { Code = nameof(PasswordRequiresDigit), Description = "La clave debe tener al menos un numero." };
    public override IdentityError PasswordRequiresLower() => new() { Code = nameof(PasswordRequiresLower), Description = "La clave debe tener al menos una minuscula." };
    public override IdentityError DuplicateUserName(string userName) => new() { Code = nameof(DuplicateUserName), Description = $"Ya existe el usuario '{userName}'." };
    public override IdentityError InvalidUserName(string? userName) => new() { Code = nameof(InvalidUserName), Description = "El usuario solo puede tener letras, numeros y . _ -" };
    public override IdentityError PasswordMismatch() => new() { Code = nameof(PasswordMismatch), Description = "La clave actual no es correcta." };
}
