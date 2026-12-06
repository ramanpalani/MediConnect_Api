using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace MediConnect.Services;

public interface ISmsVerificationService
{
    Task SendAsync(string phoneNumber, CancellationToken cancellationToken);
    Task<bool> CheckAsync(string phoneNumber, string code, CancellationToken cancellationToken);
}

public sealed class TwilioVerifyService(
    IHttpClientFactory httpClientFactory,
    IConfiguration configuration) : ISmsVerificationService
{
    private (string AccountSid, string AuthToken, string ServiceSid) Settings()
    {
        var accountSid = configuration["Twilio:AccountSid"];
        var authToken = configuration["Twilio:AuthToken"];
        var serviceSid = configuration["Twilio:VerifyServiceSid"];
        if (string.IsNullOrWhiteSpace(accountSid) || string.IsNullOrWhiteSpace(authToken) || string.IsNullOrWhiteSpace(serviceSid))
            throw new InvalidOperationException("Twilio Verify is not configured.");
        return (accountSid, authToken, serviceSid);
    }

    private HttpClient Client(string accountSid, string authToken)
    {
        var client = httpClientFactory.CreateClient(nameof(TwilioVerifyService));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(Encoding.ASCII.GetBytes($"{accountSid}:{authToken}")));
        return client;
    }

    public async Task SendAsync(string phoneNumber, CancellationToken cancellationToken)
    {
        var settings = Settings();
        using var response = await Client(settings.AccountSid, settings.AuthToken).PostAsync(
            $"https://verify.twilio.com/v2/Services/{settings.ServiceSid}/Verifications",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["To"] = phoneNumber, ["Channel"] = "sms" }),
            cancellationToken);
        if (!response.IsSuccessStatusCode) throw await ProviderException(response, cancellationToken);
    }

    public async Task<bool> CheckAsync(string phoneNumber, string code, CancellationToken cancellationToken)
    {
        var settings = Settings();
        using var response = await Client(settings.AccountSid, settings.AuthToken).PostAsync(
            $"https://verify.twilio.com/v2/Services/{settings.ServiceSid}/VerificationCheck",
            new FormUrlEncodedContent(new Dictionary<string, string> { ["To"] = phoneNumber, ["Code"] = code }),
            cancellationToken);
        if (!response.IsSuccessStatusCode) return false;
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync(cancellationToken));
        return document.RootElement.TryGetProperty("status", out var status) && status.GetString() == "approved";
    }

    private static async Task<InvalidOperationException> ProviderException(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        return new InvalidOperationException($"SMS verification provider rejected the request ({(int)response.StatusCode}): {body}");
    }
}
