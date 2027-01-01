using Microsoft.AspNetCore.Identity;

namespace SupportAssistant.Accounts;

/// <summary>Only the errors that the registration form can actually cause.</summary>
public class TurkishIdentityErrors : IdentityErrorDescriber
{
    public override IdentityError DuplicateEmail(string email) => Error("Bu e-posta adresiyle bir hesap var.");
    public override IdentityError DuplicateUserName(string userName) => DuplicateEmail(userName);
    public override IdentityError InvalidEmail(string? email) => Error("Geçerli bir e-posta adresi girin.");
    public override IdentityError InvalidUserName(string? userName) => InvalidEmail(userName);
    public override IdentityError PasswordTooShort(int length) => Error($"Şifre en az {length} karakter olmalı.");

    private static IdentityError Error(string description, [System.Runtime.CompilerServices.CallerMemberName] string code = "") =>
        new() { Code = code, Description = description };
}
