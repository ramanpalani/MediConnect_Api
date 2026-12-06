using MediConnect.Application.Services;
using MediConnect.Core.Entities;
using MediConnect.Core.Interfaces;
using MediConnect.Infrastructure.Data;
using MediConnect.Infrastructure.Interface;
using MediConnect.Infrastructure.Repositories;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.DependencyInjection.Extensions;
using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.AspNetCore.HttpOverrides;
using System.Security.Claims;
using System.Text;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.RateLimiting;
using MediConnect.Services;

var builder = WebApplication.CreateBuilder(args);

static string RequiredSecret(IConfiguration configuration, string key)
{
    var value = configuration[key];
    if (string.IsNullOrWhiteSpace(value))
        throw new InvalidOperationException($"{key} must be supplied through user secrets or environment configuration.");
    return value;
}

// --- Configure Database Context ---
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

//
var authentication = builder.Services.AddAuthentication(options =>
{
    // Set default schemes for authentication challenges
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultScheme = JwtBearerDefaults.AuthenticationScheme; // Also set default for fallback
})
// JWT Bearer Authentication
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = builder.Configuration["JwtSettings:Issuer"],
        ValidAudience = builder.Configuration["JwtSettings:Audience"],
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(RequiredSecret(builder.Configuration, "JwtSettings:Secret")))
    };
    // Optional: Add JWT validation logging for debugging
    options.Events = new JwtBearerEvents
    {
        OnAuthenticationFailed = context =>
        {
            Console.WriteLine($"JWT Authentication failed: {context.Exception.Message}");
            return Task.CompletedTask;
        },
        OnTokenValidated = async context =>
        {
            if (context.Principal?.Identity is not ClaimsIdentity identity ||
                identity.FindFirst(ClaimTypes.NameIdentifier)?.Value is not { Length: > 0 } userId)
            {
                context.Fail("The session has no account.");
                return;
            }

            var db = context.HttpContext.RequestServices.GetRequiredService<ApplicationDbContext>();
            var roles = await db.Users.Where(user => user.Id == userId && user.IsActive)
                .Select(user => (from assignment in db.UserRoles
                                 join role in db.Roles on assignment.RoleId equals role.Id
                                 where assignment.UserId == user.Id && role.Name != null
                                 select role.Name!).ToList())
                .SingleOrDefaultAsync(context.HttpContext.RequestAborted);
            if (roles is null)
            {
                context.Fail("The account is inactive or unavailable.");
                return;
            }

            foreach (var claim in identity.FindAll(identity.RoleClaimType).ToArray())
                identity.RemoveClaim(claim);
            identity.AddClaims(roles.Select(role => new Claim(identity.RoleClaimType, role)));
        }
    };
});

var googleClientId = builder.Configuration["Authentication:Google:ClientId"];
var googleClientSecret = builder.Configuration["Authentication:Google:ClientSecret"];
if (!string.IsNullOrWhiteSpace(googleClientId) && !string.IsNullOrWhiteSpace(googleClientSecret))
{
authentication.AddGoogle(options =>
{
    options.ClientId = googleClientId;
    options.ClientSecret = googleClientSecret;
    options.CallbackPath = "/signin-google"; // This must match the Redirect URI in Google Cloud Console
    // Google uses this short-lived Identity cookie only while completing the external callback.
    // API authorization itself continues to use JWT.
    options.SignInScheme = IdentityConstants.ExternalScheme;
    options.SaveTokens = false;

    // Map Google profile claims to Identity claims (optional, but useful)
    options.ClaimActions.MapJsonKey(ClaimTypes.GivenName, "given_name");
    options.ClaimActions.MapJsonKey(ClaimTypes.Surname, "family_name");
    options.ClaimActions.MapJsonKey(ClaimTypes.Email, "email");
    options.ClaimActions.MapJsonKey("picture", "picture"); // Example: if you want to store profile picture URL

    options.Events.OnCreatingTicket = context =>
    {
        var verified = (context.User.TryGetProperty("verified_email", out var basicEmail) && basicEmail.ValueKind == JsonValueKind.True) ||
            (context.User.TryGetProperty("email_verified", out var oidcEmail) && oidcEmail.ValueKind == JsonValueKind.True);
        if (verified) context.Identity?.AddClaim(new Claim("google_verified_email", "true"));
        return Task.CompletedTask;
    };
    // Handle cases where user denies access on Google's side
    options.Events.OnAccessDenied = context =>
    {
        //Console.WriteLine($"Google Access Denied: {context.Properties.Items.FirstOrDefault(x => x.Key == ".redirect")?.Value}");
        // Redirect to a specific frontend failure URL
        var failureRedirectUrl = builder.Configuration["FrontendSettings:FailureRedirectUrl"];
        if (!string.IsNullOrEmpty(failureRedirectUrl))
        {
            context.Response.Redirect(failureRedirectUrl + "?error=access_denied_by_google");
            context.HandleResponse(); // Prevent default internal redirect
        }
        return Task.CompletedTask;
    };
});
}
else
{
    Console.WriteLine("Google authentication is disabled. Configure Authentication:Google:ClientId and ClientSecret to enable it.");
}

// Configures Identity to use your custom ApplicationUser and the default IdentityRole
builder.Services.AddIdentity<ApplicationUser, ApplicationRoles>(options =>
{
    // Password settings
    options.Password.RequireDigit = true;
    options.Password.RequiredLength = 8;
    options.Password.RequireNonAlphanumeric = false;
    options.Password.RequireUppercase = true;
    options.Password.RequireLowercase = true;
    options.Password.RequiredUniqueChars = 1;

    // Lockout settings
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(30);
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.AllowedForNewUsers = true;

    // User settings
    options.User.RequireUniqueEmail = true;

    // SignIn settings (optional, good for cookie auth)
    options.SignIn.RequireConfirmedAccount = false; // Set to true if you implement email confirmation
})
.AddEntityFrameworkStores<ApplicationDbContext>() // Specifies that Identity should store its data in ApplicationDbContext
.AddDefaultTokenProviders();
builder.Services.Replace(ServiceDescriptor.Scoped<IUserValidator<ApplicationUser>, AccountValidator>());

// AddIdentity registers its own application cookie as a default scheme. Set the
// API defaults last so unauthorized API calls return 401/403 instead of an MVC
// redirect to the non-existent /Account/Login page.
builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultForbidScheme = JwtBearerDefaults.AuthenticationScheme;
});

builder.Services.ConfigureApplicationCookie(options =>
{
    options.Events.OnRedirectToLogin = context =>
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return Task.CompletedTask;
        }

        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    };
    options.Events.OnRedirectToAccessDenied = context =>
    {
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }

        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    };
});

const string CorsPolicy = "LuptubOrigins";
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
if (builder.Environment.IsDevelopment() && allowedOrigins.Length == 0)
    allowedOrigins = ["http://localhost:4200"];
if (allowedOrigins.Length == 0)
    throw new InvalidOperationException("At least one CORS origin must be configured.");

// --- Add CORS configuration to Services ---
builder.Services.AddCors(options =>
{

    options.AddPolicy(CorsPolicy, policy => policy.WithOrigins(allowedOrigins).AllowAnyHeader().AllowAnyMethod());
});

builder.Services.AddControllers();
builder.Services.AddHttpClient();
builder.Services.AddScoped<ISmsVerificationService, TwilioVerifyService>();
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("otp", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = 5,
            Window = TimeSpan.FromMinutes(10),
            QueueLimit = 0,
            AutoReplenishment = true,
        }));
});
// Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen();

//service
builder.Services.AddScoped<IUserService, UserService>();
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IEmailSender, EmailSender>();


//repository
builder.Services.AddScoped<IUserRepository, UserRepository>();

var app = builder.Build();

app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
});

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
    {
        context.Response.StatusCode = StatusCodes.Status500InternalServerError;
        await context.Response.WriteAsJsonAsync(new { message = "An unexpected error occurred." });
    }));
    if (app.Configuration.GetValue<bool>("Https:Enabled", true))
        app.UseHsts();
}

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

if (app.Configuration.GetValue<bool>("Https:Enabled", true))
    app.UseHttpsRedirection();
app.UseCors(CorsPolicy);
app.UseRateLimiter();
app.UseAuthentication(); // This authenticates the user (checks JWT, Google cookie, etc.)
app.UseAuthorization();

app.MapControllers();

app.Run();
