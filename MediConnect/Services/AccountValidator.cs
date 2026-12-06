using MediConnect.Core.Entities;
using Microsoft.AspNetCore.Identity;

namespace MediConnect.Services;

public sealed class AccountValidator(IdentityErrorDescriber errors) : UserValidator<ApplicationUser>(errors)
{
    public override async Task<IdentityResult> ValidateAsync(UserManager<ApplicationUser> manager, ApplicationUser user)
    {
        var name = user.UserName ?? string.Empty;
        if (!string.IsNullOrEmpty(user.Email) || !user.PhoneNumberConfirmed || string.IsNullOrEmpty(user.PhoneNumber) ||
            name != $"phone_{user.PhoneNumber.TrimStart('+')}")
            return await base.ValidateAsync(manager, user);

        // Verified phone-only accounts have a unique sign-in name and no email.
        var allowed = manager.Options.User.AllowedUserNameCharacters;
        if (!string.IsNullOrEmpty(allowed) && name.Any(character => !allowed.Contains(character)))
            return IdentityResult.Failed(Describer.InvalidUserName(name));

        var existing = await manager.FindByNameAsync(name);
        return existing is null || existing.Id == user.Id
            ? IdentityResult.Success
            : IdentityResult.Failed(Describer.DuplicateUserName(name));
    }
}
