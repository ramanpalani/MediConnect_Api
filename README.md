# MediConnect

## Local configuration

Keep database, authentication, and SMTP credentials in user secrets for local development.
Configure them for local development from this directory:

```powershell
dotnet user-secrets init --project .\MediConnect\MediConnect.csproj
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "<development SQL connection string>" --project .\MediConnect\MediConnect.csproj
dotnet user-secrets set "JwtSettings:Secret" "<a-random-secret-of-at-least-32-characters>" --project .\MediConnect\MediConnect.csproj
dotnet user-secrets set "Authentication:Google:ClientId" "<google-client-id>" --project .\MediConnect\MediConnect.csproj
dotnet user-secrets set "Authentication:Google:ClientSecret" "<google-client-secret>" --project .\MediConnect\MediConnect.csproj
dotnet user-secrets set "SmtpSettings:Password" "<smtp-app-password>" --project .\MediConnect\MediConnect.csproj
dotnet user-secrets set "Twilio:AccountSid" "<twilio-account-sid>" --project .\MediConnect\MediConnect.csproj
dotnet user-secrets set "Twilio:AuthToken" "<twilio-auth-token>" --project .\MediConnect\MediConnect.csproj
dotnet user-secrets set "Twilio:VerifyServiceSid" "<twilio-verify-service-sid>" --project .\MediConnect\MediConnect.csproj
```

Configure the authorized redirect URI on the Google OAuth client used by each environment.

| API environment | Google callback | Frontend destination |
| --- | --- | --- |
| Development | `https://localhost:7101/signin-google` | `http://localhost:4200/` |
| Production | `https://luptub.com/signin-google` | `https://luptub.com/` |

Run the API with the `https` launch profile locally. The deployed API uses
the Production settings when its ASP.NET Core environment is Production.

For SMS login, create a Twilio Verify Service and use its `VA...` service SID.
Phone numbers are accepted only in E.164 format.

Rotate the previously committed Google and SMTP credentials before using this
application. Production deployments should supply the same keys through the
platform secret manager or environment variables. Set
`ConnectionStrings__DefaultConnection` to the production SQL connection string.
