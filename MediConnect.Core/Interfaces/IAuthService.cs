using MediConnect.Application.DTOs;
using MediConnect.Core.Entities;
using Microsoft.AspNetCore.Identity;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MediConnect.Core.Interfaces
{
    public interface IAuthService
    { 
        Task<IdentityResult> RegisterUserAsync(ApplicationUser user, string password, string roleName);

        Task<SignInResult> LoginAsync(string email, string password, bool rememberMe);

        Task LogoutAsync();
        Task<AuthResult> ForgotPasswordAsync(ForgotPasswordRequestDto request, string resetPasswordUrlBase);
        Task<AuthResult> ResetPasswordAsync(ResetPasswordRequestDto request);
    }
}
