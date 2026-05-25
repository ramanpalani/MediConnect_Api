using MediConnect.Application.Services;
using MediConnect.Core.Entities;
using MediConnect.Core.Interfaces;
using MediConnect.Infrastructure.Data;
using MediConnect.Infrastructure.Interface;
using MediConnect.Infrastructure.Repositories;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.Security.Claims;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// --- Configure Database Context ---
builder.Services.AddDbContext<ApplicationDbContext>(options =>
    options.UseSqlServer(builder.Configuration.GetConnectionString("DefaultConnection")));

// Add services to the container.
builder.Services.AddAutoMapper(typeof(MediConnect.Application.Mappers.Mappers).Assembly);

//
builder.Services.AddAuthentication(options =>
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
        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(builder.Configuration["JwtSettings:Secret"]))
    };
    // Optional: Add JWT validation logging for debugging
    options.Events = new JwtBearerEvents
    {
        OnAuthenticationFailed = context =>
        {
            Console.WriteLine($"JWT Authentication failed: {context.Exception.Message}");
            return Task.CompletedTask;
        },
        OnTokenValidated = context =>
        {
            Console.WriteLine("JWT Token successfully validated!");
            return Task.CompletedTask;
        }
    };
})
// Google Authentication
.AddGoogle(options =>
{
    options.ClientId = builder.Configuration["Authentication:Google:ClientId"];
    options.ClientSecret = builder.Configuration["Authentication:Google:ClientSecret"];
    options.CallbackPath = "/signin-google"; // This must match the Redirect URI in Google Cloud Console
    options.SaveTokens = true; // Important if you need Google's access/refresh tokens

    // Map Google profile claims to Identity claims (optional, but useful)
    options.ClaimActions.MapJsonKey(ClaimTypes.GivenName, "given_name");
    options.ClaimActions.MapJsonKey(ClaimTypes.Surname, "family_name");
    options.ClaimActions.MapJsonKey(ClaimTypes.Email, "email");
    options.ClaimActions.MapJsonKey("picture", "picture"); // Example: if you want to store profile picture URL

    // Optional: Add events for debugging Google authentication flow
    options.Events.OnCreatingTicket = context =>
    {
        Console.WriteLine("\n--- Google Authentication Ticket Created ---");
        foreach (var claim in context.Identity.Claims)
        {
            Console.WriteLine($"Claim: {claim.Type} = {claim.Value}");
        }
        Console.WriteLine("-------------------------------------------\n");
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
.AddDefaultTokenProviders(); // Required for password resets, email confirmations, etc.

const string MyAllowAllOrigins = "_myAllowAllOrigins";

// --- Add CORS configuration to Services ---
builder.Services.AddCors(options =>
{

    options.AddPolicy(name: MyAllowAllOrigins,
                      builder =>
                      {
                          builder.AllowAnyOrigin() // Add your production frontend origin
                                 .AllowAnyHeader()
                                 .AllowAnyMethod();
                      });
});

builder.Services.AddControllers();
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

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseHttpsRedirection();
app.UseCors(MyAllowAllOrigins);
app.UseAuthentication(); // This authenticates the user (checks JWT, Google cookie, etc.)
app.UseAuthorization();

app.MapControllers();

app.Run();
