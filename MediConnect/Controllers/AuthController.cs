using AutoMapper; // For mapping DTOs to entities
using MediConnect.Application.DTOs;
using MediConnect.Core.Entities; // For Users
using MediConnect.Core.Interfaces;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration; // To access appsettings.json for JWT settings
using Microsoft.IdentityModel.Tokens; // For SymmetricSecurityKey
using System.IdentityModel.Tokens.Jwt; // For JwtSecurityToken, JwtSecurityTokenHandler
using System.Security.Claims;
using System.Text;

namespace MediConnect.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class AuthController : ControllerBase
    {
        private readonly IAuthService _authService;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly SignInManager<ApplicationUser> _signInManager;
        private readonly IMapper _mapper;
        private readonly ILogger<AuthController> _logger;
        private readonly IConfiguration _configuration;

        public AuthController(
            IAuthService authService,
            UserManager<ApplicationUser> userManager,
            SignInManager<ApplicationUser> signInManager,
            IMapper mapper,
            ILogger<AuthController> logger,
            IConfiguration configuration)
        {
            _authService = authService;
            _userManager = userManager;
            _signInManager = signInManager;
            _mapper = mapper;
            _logger = logger;
            _configuration = configuration;
        }

       
        [HttpPost("register")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> Register([FromBody] RegisterRequestDto request)
        {
            if (!ModelState.IsValid)
            {
                _logger.LogWarning("Register attempt failed due to invalid model state for email: {Email}", request.Email);
                return BadRequest(ModelState);
            }

            var user = _mapper.Map<ApplicationUser>(request);
            user.UserName = request.Email;

            try
            {
                var result = await _authService.RegisterUserAsync(user, request.Password, request.Role);

                if (result.Succeeded)
                {
                    _logger.LogInformation("User '{Email}' registered successfully with role '{Role}'. User ID: {UserId}", request.Email, request.Role, user.Id);

                    var roles = await _userManager.GetRolesAsync(user);
                    var userResponse = _mapper.Map<UserResponseDto>(user);
                    userResponse.Roles = roles.ToList();

                    return Ok(new { Message = "User registered successfully.", User = userResponse });
                }
                else
                {
                    foreach (var error in result.Errors)
                    {
                        ModelState.AddModelError(string.Empty, error.Description);
                        _logger.LogWarning("Registration error for user '{Email}': {ErrorDescription}", request.Email, error.Description);
                    }
                    return BadRequest(ModelState);
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An unexpected error occurred during user registration for '{Email}'.", request.Email);
                return StatusCode(StatusCodes.Status500InternalServerError, new { Message = "An unexpected error occurred during registration. Please try again later." });
            }
        }

      
        [HttpPost("login")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> Login([FromBody] LoginRequestDto request)
        {
            if (!ModelState.IsValid)
            {
                _logger.LogWarning("Login attempt failed due to invalid model state for email: {Email}", request.Email);
                return BadRequest(ModelState);
            }

            try
            {
                var result = await _authService.LoginAsync(request.Email, request.Password, request.RememberMe);

                if (result.Succeeded)
                {
                    var user = await _userManager.FindByEmailAsync(request.Email);
                    if (user == null)
                    {
                        _logger.LogError("Login succeeded for email '{Email}', but user object could not be retrieved from UserManager.", request.Email);
                        return Unauthorized(new { Message = "An authentication error occurred. Please try again." });
                    }

                    var tokenString = await GenerateJwtToken(user);
                    _logger.LogInformation("User '{Email}' logged in successfully and JWT token generated.", request.Email);

                    var roles = await _userManager.GetRolesAsync(user);
                    var userResponse = _mapper.Map<UserResponseDto>(user);
                    userResponse.Roles = roles.ToList();

                    return Ok(new { Message = "Login successful.", AccessToken = tokenString, User = userResponse });
                }
                else if (result.IsLockedOut)
                {
                    _logger.LogWarning("Login failed for user '{Email}': Account locked out.", request.Email);
                    return Unauthorized(new { Message = "Your account is locked out. Please try again later." });
                }
                else if (result.IsNotAllowed)
                {
                    _logger.LogWarning("Login failed for user '{Email}': Not allowed (e.g., email not confirmed).", request.Email);
                    return Unauthorized(new { Message = "Login not allowed. Your account might require email confirmation." });
                }
                else
                {
                    _logger.LogWarning("Invalid login attempt for user '{Email}'.", request.Email);
                    return Unauthorized(new { Message = "Invalid email or password." });
                }
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An unexpected error occurred during user login for '{Email}'.", request.Email);
                return StatusCode(StatusCodes.Status500InternalServerError, new { Message = "An unexpected error occurred during login. Please try again later." });
            }
        }

       
        [HttpPost("logout")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> Logout()
        {
            try
            {
                await _authService.LogoutAsync();
                _logger.LogInformation("User logged out successfully.");
                return Ok(new { Message = "Logged out successfully." });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "An error occurred during logout.");
                return StatusCode(StatusCodes.Status500InternalServerError, new { Message = "An error occurred during logout." });
            }
        }

        // --- Private Helper for JWT Token Generation ---
        private async Task<string> GenerateJwtToken(ApplicationUser user)
        {
            var jwtSettings = _configuration.GetSection("JwtSettings");
            var secret = jwtSettings["Secret"] ?? throw new InvalidOperationException("JWT Secret not found in configuration.");
            var issuer = jwtSettings["Issuer"] ?? throw new InvalidOperationException("JWT Issuer not found in configuration.");
            var audience = jwtSettings["Audience"] ?? throw new InvalidOperationException("JWT Audience not found in configuration.");
            var tokenExpirationMinutes = int.Parse(jwtSettings["AccessTokenExpirationMinutes"] ?? "60");

            var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secret));
            var creds = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);

            var claims = new List<Claim>
            {
                new Claim(JwtRegisteredClaimNames.Sub, user.Id),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString()),
                new Claim(JwtRegisteredClaimNames.Email, user.Email ?? string.Empty),
                new Claim(ClaimTypes.NameIdentifier, user.Id),
                new Claim(ClaimTypes.Name, user.UserName ?? string.Empty),
                new Claim(ClaimTypes.GivenName, user.FirstName),
                new Claim(ClaimTypes.Surname, user.LastName)
            };

            var userRoles = await _userManager.GetRolesAsync(user);
            foreach (var role in userRoles)
            {
                claims.Add(new Claim(ClaimTypes.Role, role));
            }

            var token = new JwtSecurityToken(
                issuer: issuer,
                audience: audience,
                claims: claims,
                expires: DateTime.Now.AddMinutes(tokenExpirationMinutes),
                signingCredentials: creds
            );

            return new JwtSecurityTokenHandler().WriteToken(token);
        }

        [HttpPost("forgot-password")]
        public async Task<IActionResult> ForgotPassword([FromBody] ForgotPasswordRequestDto request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            var frontendResetPasswordUrl = _configuration["FrontendSettings:ResetPasswordUrl"];
            if (string.IsNullOrEmpty(frontendResetPasswordUrl))
            {
                // This indicates a critical configuration error. Log it.
                Console.Error.WriteLine("FrontendSettings:ResetPasswordUrl is not configured in appsettings.json!");
                return StatusCode(500, new { Message = "Server configuration error for password reset." });
            }

            // Delegate to AuthService
            var result = await _authService.ForgotPasswordAsync(request, frontendResetPasswordUrl);

            // Always return success from controller level for security
            return Ok(new { result.Message });
        }

        // --- Refactored: Reset Password Endpoint ---
        [HttpPost("reset-password")]
        public async Task<IActionResult> ResetPassword([FromBody] ResetPasswordRequestDto request)
        {
            if (!ModelState.IsValid)
            {
                return BadRequest(ModelState);
            }

            // Delegate to AuthService
            var result = await _authService.ResetPasswordAsync(request);

            if (result.Succeeded)
            {
                return Ok(new { result.Message });
            }
            else
            {
                return BadRequest(new { result.Message, result.Errors });
            }
        }

        [HttpGet("external-login")] // This makes the full path /api/Auth/external-login
        public IActionResult ExternalLogin(string provider, string? returnUrl = null)
        {
            if (string.IsNullOrEmpty(provider))
            {
                return BadRequest("External login provider is required.");
            }

            // Construct the callback URL where Google will redirect to AFTER Google authenticates the user.
            // This is your API's /signin-google endpoint.
            var redirectUrl = Url.Action(nameof(ExternalLoginCallback), "Auth", new { ReturnUrl = returnUrl });

            // Configure the authentication properties for the external provider (Google in this case).
            // This tells ASP.NET Core where to send the user for login and what to do on callback.
            var properties = _signInManager.ConfigureExternalAuthenticationProperties(provider, redirectUrl);

            // Issue a challenge. This triggers the external authentication middleware
            // (the one configured with .AddGoogle in Program.cs)
            // which then redirects the user's browser to Google's login page.
            return new ChallengeResult(provider, properties);
        }

        // --- ADD OR VERIFY THIS METHOD ---
        // This is the callback endpoint that Google redirects to after successful authentication.
        // It's configured as /signin-google in Program.cs's .AddGoogle options.
        [HttpGet("signin-google")] // This route MUST match the CallbackPath in Program.cs
        public async Task<IActionResult> ExternalLoginCallback(string? returnUrl = null, string? remoteError = null)
        {
            var successRedirectUrl = _configuration["FrontendSettings:SuccessRedirectUrl"];
            var failureRedirectUrl = _configuration["FrontendSettings:FailureRedirectUrl"];

            if (string.IsNullOrEmpty(successRedirectUrl) || string.IsNullOrEmpty(failureRedirectUrl))
            {
                Console.Error.WriteLine("FrontendSettings:SuccessRedirectUrl or FailureRedirectUrl is not configured!");
                // Consider logging more details or throwing an exception in dev env
                return Redirect("/error-page?msg=configuration_error"); // Fallback redirect
            }

            // Handle errors from external provider (e.g., user denied access)
            if (remoteError != null)
            {
                Console.Error.WriteLine($"Error from external provider: {remoteError}");
                return Redirect(failureRedirectUrl + $"?error={Uri.EscapeDataString(remoteError)}");
            }

            // Get the information about the user from the external login provider (Google)
            var info = await _signInManager.GetExternalLoginInfoAsync();
            if (info == null)
            {
                Console.Error.WriteLine("Error loading external login information from Google.");
                return Redirect(failureRedirectUrl + "?error=external_login_info_missing");
            }

            // Try to sign in the user if they already have an account linked to this external login
            var signInResult = await _signInManager.ExternalLoginSignInAsync(info.LoginProvider, info.ProviderKey, isPersistent: false, bypassTwoFactor: true);

            if (signInResult.Succeeded)
            {
                // User exists and was signed in using this external login.
                // Now, generate your own JWT for this authenticated user.
                var user = await _userManager.FindByLoginAsync(info.LoginProvider, info.ProviderKey);
                if (user == null) // Should not happen if signInResult.Succeeded is true
                {
                    Console.Error.WriteLine("User found by external login, but UserManager.FindByLoginAsync returned null. This is unexpected.");
                    return Redirect(failureRedirectUrl + "?error=user_not_found_after_signin");
                }
                var token = await GenerateJwtToken(user);
                var userRoles = await _userManager.GetRolesAsync(user);

                // Redirect the user's browser to your frontend success page with the JWT
                return Redirect($"{successRedirectUrl}?token={Uri.EscapeDataString(token)}&email={Uri.EscapeDataString(user.Email ?? "")}&roles={Uri.EscapeDataString(string.Join(",", userRoles))}");
            }
            else if (signInResult.IsLockedOut)
            {
                Console.WriteLine($"User '{info.Principal.Identity?.Name}' is locked out.");
                return Redirect(failureRedirectUrl + "?error=locked_out");
            }
            else
            {
                // User does not have an account linked to this external login.
                // This means it's a new user coming from Google, so create a new account for them.

                var email = info.Principal.FindFirstValue(ClaimTypes.Email);
                if (string.IsNullOrEmpty(email))
                {
                    Console.Error.WriteLine("Email claim not found from external Google provider. Cannot create user.");
                    return Redirect(failureRedirectUrl + "?error=email_missing_from_google");
                }

                // Check if a user with this email already exists but without this external login linked
                var existingUser = await _userManager.FindByEmailAsync(email);
                if (existingUser != null)
                {
                    // User exists with this email, but isn't linked to Google.
                    // Link the Google login to the existing user.
                    var addLoginResult = await _userManager.AddLoginAsync(existingUser, info);
                    if (addLoginResult.Succeeded)
                    {
                        await _signInManager.SignInAsync(existingUser, isPersistent: false);
                        var token = await  GenerateJwtToken(existingUser);
                        var userRoles = await _userManager.GetRolesAsync(existingUser);
                        return Redirect($"{successRedirectUrl}?token={Uri.EscapeDataString(token)}&email={Uri.EscapeDataString(existingUser.Email ?? "")}&roles={Uri.EscapeDataString(string.Join(",", userRoles))}");
                    }
                    else
                    {
                        Console.Error.WriteLine($"Failed to link external login for existing user: {string.Join(", ", addLoginResult.Errors.Select(e => e.Description))}");
                        return Redirect(failureRedirectUrl + "?error=link_existing_user_failed");
                    }
                }

                // If no existing user with this email, create a completely new user
                var user = new ApplicationUser
                {
                    UserName = email, // Typically, UserName is set to Email for simplicity
                    Email = email,
                    EmailConfirmed = true, // Often set to true for external logins as identity is confirmed by provider
                    FirstName = info.Principal.FindFirstValue(ClaimTypes.GivenName) ?? "External",
                    LastName = info.Principal.FindFirstValue(ClaimTypes.Surname) ?? "User"
                    // You can add more claims/properties here if available from Google, e.g., ProfilePictureUrl
                    // ProfilePictureUrl = info.Principal.FindFirstValue("picture")
                };

                var createResult = await _userManager.CreateAsync(user);
                if (createResult.Succeeded)
                {
                    // Assign default role (e.g., "User")
                    await _userManager.AddToRoleAsync(user, "User");

                    // Add the external login info to the newly created user
                    var addLoginResult = await _userManager.AddLoginAsync(user, info);
                    if (addLoginResult.Succeeded)
                    {
                        await _signInManager.SignInAsync(user, isPersistent: false); // Sign in the new user
                        var token = await GenerateJwtToken(user);
                        var userRoles = await _userManager.GetRolesAsync(user);
                        return Redirect($"{successRedirectUrl}?token={Uri.EscapeDataString(token)}&email={Uri.EscapeDataString(user.Email ?? "")}&roles={Uri.EscapeDataString(string.Join(",", userRoles))}");
                    }
                    else
                    {
                        // If adding login fails, delete the user to prevent orphaned accounts
                        await _userManager.DeleteAsync(user);
                        Console.Error.WriteLine($"Failed to add external login for new user: {string.Join(", ", addLoginResult.Errors.Select(e => e.Description))}");
                        return Redirect(failureRedirectUrl + "?error=add_login_failed");
                    }
                }
                else
                {
                    Console.Error.WriteLine($"Failed to create new user from external login: {string.Join(", ", createResult.Errors.Select(e => e.Description))}");
                    return Redirect(failureRedirectUrl + "?error=create_user_failed");
                }
            }
        }
    }
}
