using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Certificates.Web.Services.Mail;

/// <summary>
/// Settings under "Mail". Mode: "Graph" (send through Microsoft 365 as the no-reply mailbox, on the server, the same
/// way as the complaints portal), "Folder" (save each email as an .html file instead, for testing on a laptop) or
/// "Off" (email buttons refuse to send).
/// </summary>
public sealed class MailOptions
{
    public const string Section = "Mail";

    public string Mode { get; set; } = "Off";

    /// <summary>Folder mode: where the files go. A relative path is inside the portal's own folder.</summary>
    public string? Folder { get; set; }

    /// <summary>The no-reply mailbox, e.g. noreply@alrayahdrivingschool.qa.</summary>
    public string? Sender { get; set; }
    public string? DisplayName { get; set; }

    /// <summary>Microsoft 365 app registration (the same kind as the existing portals' MicrosoftMail_* settings).</summary>
    public string? TenantId { get; set; }
    public string? ClientId { get; set; }
    public string? ClientSecret { get; set; }

    /// <summary>Optional line at the bottom of every email, such as "Call us on 4000 0000".</summary>
    public string? ContactText { get; set; }

    /// <summary>Microsoft 365 allows about 30 messages a minute per mailbox; stay a little under it.</summary>
    public int MessagesPerMinute { get; set; } = 25;

    public bool Enabled => Mode.Equals("Graph", StringComparison.OrdinalIgnoreCase) || Mode.Equals("Folder", StringComparison.OrdinalIgnoreCase);

    // Microsoft's addresses. Changed only by tests.
    public string LoginBaseUrl { get; set; } = "https://login.microsoftonline.com/";
    public string GraphBaseUrl { get; set; } = "https://graph.microsoft.com/";
}

/// <summary>One email. <paramref name="FromName"/> is the sender name shown to the recipient (the branch name); empty = Mail:DisplayName.</summary>
public sealed record OutgoingEmail(string To, string Subject, string Html, string? FromName = null);

/// <summary>Thrown with a reason that is safe to show on the Emails page (never a secret).</summary>
public class MailNotSentException(string reason) : Exception(reason);

/// <summary>Microsoft 365 asked us to slow down; try again after <see cref="RetryAfter"/>.</summary>
public sealed class MailThrottledException(TimeSpan retryAfter) : MailNotSentException("Microsoft 365 asked to slow down; will retry.")
{
    public TimeSpan RetryAfter { get; } = retryAfter;
}

public interface IMailSender
{
    /// <summary>False for the laptop's test mode, so the Emails page never says "sent" when nothing left the laptop.</summary>
    bool SendsForReal { get; }
    Task SendAsync(OutgoingEmail email, CancellationToken cancellationToken);
}

/// <summary>Sends through Microsoft Graph as the no-reply mailbox (app registration with Mail.Send).</summary>
public sealed class GraphMailSender(IHttpClientFactory httpClients, IOptions<MailOptions> options, ILogger<GraphMailSender> logger) : IMailSender
{
    public const string HttpClientName = "graph-mail";
    public bool SendsForReal => true;
    private readonly ConcurrentDictionary<string, (string Token, DateTime ExpiresUtc)> _token = new();

    public async Task SendAsync(OutgoingEmail email, CancellationToken cancellationToken)
    {
        var o = options.Value;
        if (!IsSet(o)) throw new MailNotSentException("Email isn't set up on the server yet (Mail settings).");
        var http = httpClients.CreateClient(HttpClientName);

        var token = await TokenAsync(http, o, cancellationToken);
        var url = $"{o.GraphBaseUrl.TrimEnd('/')}/v1.0/users/{Uri.EscapeDataString(o.Sender!)}/sendMail";
        var message = new Dictionary<string, object>
        {
            ["subject"] = email.Subject,
            ["body"] = new { contentType = "HTML", content = email.Html },
            ["toRecipients"] = new[] { new { emailAddress = new { address = email.To } } },
        };
        var fromName = string.IsNullOrWhiteSpace(email.FromName) ? o.DisplayName : email.FromName;
        if (!string.IsNullOrWhiteSpace(fromName))
            message["from"] = new { emailAddress = new { address = o.Sender, name = fromName } };
        // A copy goes to the no-reply mailbox's Sent Items, so anyone with access can see what was sent.
        var payload = new { message, saveToSentItems = true };

        using var request = new HttpRequestMessage(HttpMethod.Post, url) { Content = JsonContent.Create(payload) };
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        using var response = await http.SendAsync(request, cancellationToken);
        if (response.IsSuccessStatusCode) return;

        if (response.StatusCode == HttpStatusCode.TooManyRequests || response.StatusCode == HttpStatusCode.ServiceUnavailable)
        {
            var wait = response.Headers.RetryAfter?.Delta ?? TimeSpan.FromSeconds(60);
            throw new MailThrottledException(wait < TimeSpan.FromSeconds(5) ? TimeSpan.FromSeconds(5) : wait);
        }
        if (response.StatusCode == HttpStatusCode.Unauthorized) _token.Clear();
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        logger.LogWarning("Microsoft 365 refused an email: {Status} {Body}", (int)response.StatusCode, body);
        throw new MailNotSentException($"Microsoft 365 refused the email ({(int)response.StatusCode}{ErrorCode(body)}).");
    }

    private async Task<string> TokenAsync(HttpClient http, MailOptions o, CancellationToken cancellationToken)
    {
        if (_token.TryGetValue("t", out var cached) && cached.ExpiresUtc > DateTime.UtcNow.AddMinutes(2)) return cached.Token;

        var url = $"{o.LoginBaseUrl.TrimEnd('/')}/{Uri.EscapeDataString(o.TenantId!)}/oauth2/v2.0/token";
        using var response = await http.PostAsync(url, new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials",
            ["client_id"] = o.ClientId!,
            ["client_secret"] = o.ClientSecret!,
            ["scope"] = "https://graph.microsoft.com/.default",
        }), cancellationToken);
        var body = await response.Content.ReadAsStringAsync(cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            logger.LogWarning("Microsoft 365 sign-in failed: {Status} {Body}", (int)response.StatusCode, body);
            throw new MailNotSentException($"The portal couldn't sign in to Microsoft 365 to send email ({(int)response.StatusCode}).");
        }

        using var json = JsonDocument.Parse(body);
        var token = json.RootElement.GetProperty("access_token").GetString()!;
        var seconds = json.RootElement.TryGetProperty("expires_in", out var e) && e.TryGetInt32(out var s) ? s : 3600;
        _token["t"] = (token, DateTime.UtcNow.AddSeconds(seconds));
        return token;
    }

    private static bool IsSet(MailOptions o) =>
        new[] { o.Sender, o.TenantId, o.ClientId, o.ClientSecret }
            .All(v => !string.IsNullOrWhiteSpace(v) && !v.StartsWith("CHANGE-ME", StringComparison.OrdinalIgnoreCase));

    private static string ErrorCode(string body)
    {
        try
        {
            using var json = JsonDocument.Parse(body);
            return json.RootElement.TryGetProperty("error", out var error) && error.TryGetProperty("code", out var code) ? ", " + code.GetString() : "";
        }
        catch (JsonException) { return ""; }
    }
}

/// <summary>Laptop testing: saves each email as an .html file instead of sending it, so no real student gets one.</summary>
public sealed class FolderMailSender(IOptions<MailOptions> options, IHostEnvironment environment) : IMailSender
{
    public bool SendsForReal => false;

    public async Task SendAsync(OutgoingEmail email, CancellationToken cancellationToken)
    {
        var o = options.Value;
        var folder = o.Folder;
        if (string.IsNullOrWhiteSpace(folder)) throw new MailNotSentException("No folder is set for test emails (Mail:Folder).");
        if (!Path.IsPathRooted(folder)) folder = Path.Combine(environment.ContentRootPath, folder);
        Directory.CreateDirectory(folder);

        var fromName = string.IsNullOrWhiteSpace(email.FromName) ? o.DisplayName : email.FromName;
        var sender = string.IsNullOrWhiteSpace(fromName) ? o.Sender : $"{fromName} <{o.Sender}>";
        var safeTo = string.Concat(email.To.Select(ch => char.IsLetterOrDigit(ch) || ch is '.' or '@' or '-' ? ch : '_'));
        var path = Path.Combine(folder, $"{DateTime.UtcNow:yyyyMMdd-HHmmss-fff}-{safeTo}.html");
        var header = $"<!-- From: {sender ?? "(not set)"} | To: {email.To} | Subject: {email.Subject} -->\n";
        await File.WriteAllTextAsync(path, header + email.Html, cancellationToken);
    }
}

/// <summary>Used when Mail:Mode is "Off".</summary>
public sealed class DisabledMailSender : IMailSender
{
    public bool SendsForReal => false;
    public Task SendAsync(OutgoingEmail email, CancellationToken cancellationToken) =>
        throw new MailNotSentException("Email is turned off (Mail:Mode is Off).");
}
