using MediConnect.Application.DTOs;
using MediConnect.Core.Entities;
using MediConnect.Core.Interfaces;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace MediConnect.Application.Services
{
    public class AuthService : IAuthService
    {
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly RoleManager<ApplicationRoles> _roleManager;
        private readonly ILogger<AuthService> _logger;
        private readonly IEmailSender _emailSender;

        public AuthService(
            UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser> signInManager,
            RoleManager<ApplicationRoles> roleManager,
            ILogger<AuthService> logger,
            IEmailSender emailSender
            /* IMapper mapper */)
        {
            _userManager = userManager;
            _signInManager = signInManager;
            _roleManager = roleManager;
            _logger = logger;
            _emailSender = emailSender;
        }

        public async Task<IdentityResult> RegisterUserAsync(ApplicationUser user, string password, string roleName)
        {
            if (string.IsNullOrWhiteSpace(roleName))
            {
                _logger.LogWarning("Registration failed for user '{Email}': Role name cannot be empty.", user.Email);
                return IdentityResult.Failed(new IdentityError { Description = "Role name cannot be empty or null." });
            }

            // 1. Ensure the specified role exists
            bool roleExists = await _roleManager.RoleExistsAsync(roleName);
            if (!roleExists)
            {
                // Option A: Log and fail if role does not exist (stricter, assumes roles are seeded)
                _logger.LogWarning("Registration failed for user '{Email}': Role '{RoleName}' does not exist.", user.Email, roleName);
                return IdentityResult.Failed(new IdentityError { Description = $"Role '{roleName}' does not exist." });

                // Option B: Attempt to create the role if it doesn't exist (less common for specific registration roles,
                //          but useful if roles are dynamically created by admin)
                // var createRoleResult = await _roleManager.CreateAsync(new ApplicationRole { Name = roleName });
                // if (!createRoleResult.Succeeded)
                // {
                //     _logger.LogError("Failed to create role '{RoleName}' during registration for user '{Email}': {Errors}",
                //         roleName, user.Email, string.Join(", ", createRoleResult.Errors.Select(e => e.Description)));
                //     return IdentityResult.Failed(new IdentityError { Description = $"Failed to create role '{roleName}'." });
                // }
            }

            // 2. Create the user
            var createUserResult = await _userManager.CreateAsync(user, password);

            if (!createUserResult.Succeeded)
            {
                _logger.LogWarning("Failed to create user '{Email}': {Errors}",
                    user.Email, string.Join(", ", createUserResult.Errors.Select(e => e.Description)));
                return createUserResult; // Return the specific errors from user creation
            }

            // 3. Assign the user to the specified role
            var addRoleResult = await _userManager.AddToRoleAsync(user, roleName);

            if (!addRoleResult.Succeeded)
            {
                _logger.LogError("Failed to assign role '{RoleName}' to user '{Email}' after creation: {Errors}. Deleting user.",
                    roleName, user.Email, string.Join(", ", addRoleResult.Errors.Select(e => e.Description)));

                // Critical: If role assignment fails, you should clean up the user account created.
                // This maintains data integrity. In a more complex scenario, consider transaction management.
                await _userManager.DeleteAsync(user); // Deletes the user from AspNetUsers table
                return IdentityResult.Failed(new IdentityError { Description = "Failed to assign role to user after creation. User account rolled back." });
            }

            _logger.LogInformation("Successfully registered user '{Email}' and assigned role '{RoleName}'.", user.Email, roleName);
            return IdentityResult.Success;
        }

        public async Task<SignInResult> LoginAsync(string email, string password, bool rememberMe)
        {
            if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
            {
                _logger.LogWarning("Login attempt with empty email or password.");
                return SignInResult.Failed;
            }

            // Find the user by email first
            var user = await _userManager.FindByEmailAsync(email);
            if (user == null)
            {
                _logger.LogWarning("Login attempt for non-existent email: {Email}", email);
                return SignInResult.Failed; // Return generic failed to prevent user enumeration
            }

            if (!user.IsActive)
            {
                _logger.LogWarning("Login attempt for deactivated user: {Email}", email);
                return SignInResult.Failed;
            }

            // Check if the user is locked out before attempting password check
            if (await _userManager.IsLockedOutAsync(user))
            {
                _logger.LogWarning("Login attempt for user '{Email}' failed: Account locked out.", email);
                return SignInResult.LockedOut;
            }

            // If RequireConfirmedAccount is true in Identity options, check this
            // if (_userManager.Options.SignIn.RequireConfirmedAccount && !await _userManager.IsEmailConfirmedAsync(user))
            // {
            //     _logger.LogWarning("Login attempt for user '{Email}' failed: Email not confirmed.", email);
            //     return SignInResult.IsNotAllowed;
            // }

            // Attempt password sign-in
            // lockoutOnFailure: true means that if password check fails, increment access failed count
            // and potentially lock out the user based on Identity options.
            var result = await _signInManager.PasswordSignInAsync(user, password, rememberMe, lockoutOnFailure: true);

            if (result.Succeeded)
            {
                _logger.LogInformation("User '{Email}' logged in successfully.", email);
            }
            else if (result.IsLockedOut)
            {
                _logger.LogWarning("User '{Email}' account locked out after failed login attempt.", email);
            }
            else if (result.IsNotAllowed)
            {
                _logger.LogWarning("User '{Email}' login not allowed.", email);
            }
            else
            {
                _logger.LogWarning("Invalid password attempt for user '{Email}'.", email);
            }

            return result;
        }

        public async Task LogoutAsync()
        {
            // For cookie-based authentication, this clears the authentication cookie.
            // For JWTs, this mostly serves as an explicit signal and doesn't invalidate the token on the server
            // unless you implement a token revocation mechanism (e.g., blacklist, short-lived tokens with refresh).
            await _signInManager.SignOutAsync();
            _logger.LogInformation("AuthService: SignOutAsync completed.");
        }

        public async Task<AuthResult> ForgotPasswordAsync(ForgotPasswordRequestDto request, string resetPasswordUrlBase)
        {
            var user = await _userManager.FindByEmailAsync(request.Email);

            if (user == null)
            {
                // Security best practice: return success even if user not found
                return new AuthResult { Succeeded = true, Message = "If an account with that email exists, a password reset link has been sent." };
            }

            var token = await _userManager.GeneratePasswordResetTokenAsync(user);

            // Encode token and email for URL safety
            var encodedToken = System.Web.HttpUtility.UrlEncode(token);
            var encodedEmail = Uri.EscapeDataString(user.Email);

            var resetLink = $"{resetPasswordUrlBase}?token={encodedToken}&email={encodedEmail}";

            try
            {
                await _emailSender.SendEmailAsync(
                    request.Email,
                    "MediConnect: Reset Your Password",
                    $"Please reset your password by clicking this link: <a href='{resetLink}'>Reset Password</a><br><br>If you did not request a password reset, please ignore this email."
                );
                return new AuthResult { Succeeded = true, Message = "If an account with that email exists, a password reset link has been sent." };
            }
            catch (Exception ex)
            {
                // Log the actual exception internally
                Console.Error.WriteLine($"Error sending password reset email to {request.Email}: {ex.Message}");
                // Return a generic success to the client for security
                return new AuthResult { Succeeded = true, Message = "If an account with that email exists, a password reset link has been sent." };
            }
        }

        // NEW: Reset Password Logic in Service
        public async Task<AuthResult> ResetPasswordAsync(ResetPasswordRequestDto request)
        {
            var user = await _userManager.FindByEmailAsync(request.Email);
            if (user == null)
            {
                return new AuthResult { Succeeded = false, Message = "Invalid password reset request or user not found." };
            }

            //var decodedToken = request.Token.Replace(" ", "+"); // Common fix for URL-encoded tokens
            var decodedToken = Uri.UnescapeDataString(request.Token);

            var result = await _userManager.ResetPasswordAsync(user, decodedToken, request.NewPassword);

            if (result.Succeeded)
            {
                return new AuthResult { Succeeded = true, Message = "Password has been reset successfully." };
            }
            else
            {
                return new AuthResult { Succeeded = false, Message = "Password reset failed.", Errors = result.Errors.Select(e => e.Description) };
            }
        }
    }
}
