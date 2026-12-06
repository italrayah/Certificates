using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Certificates.Web.Services;

/// <summary>Settings from the "Certificates" section of appsettings.</summary>
public sealed class CertificateOptions
{
    public const string Section = "Certificates";

    /// <summary>Letters before the number, e.g. RDSC in RDSC000025.</summary>
    public string NumberPrefix { get; set; } = "RDSC";

    /// <summary>How many digits the number is padded to (6 gives RDSC000025).</summary>
    public int NumberDigits { get; set; } = 6;

    /// <summary>The certificate date is today (school time) plus this many days.</summary>
    public int IssueDateOffsetDays { get; set; } = 2;

    /// <summary>IANA time zone used to decide what "today" is.</summary>
    public string TimeZone { get; set; } = "Asia/Qatar";

    /// <summary>
    /// Public address the QR code points to, e.g. https://certificates.rds.qa. Leave empty to use the address
    /// the portal was opened with (fine for testing; set it on the server so printed QR codes never change).
    /// </summary>
    public string PublicBaseUrl { get; set; } = "";
}

/// <summary>Pure rules (no database) so they can be unit tested.</summary>
public static partial class CertificateRules
{
    public static readonly CultureInfo DisplayCulture = CultureInfo.InvariantCulture;

    public static string FormatNumber(string prefix, int digits, int serial) =>
        prefix + serial.ToString(CultureInfo.InvariantCulture).PadLeft(Math.Max(1, digits), '0');

    /// <summary>
    /// Finds the time zone. Older Windows servers (before Server 2019) don't know IANA names such as "Asia/Qatar",
    /// so the Windows name is tried too ("Arab Standard Time" is UTC+3, Qatar and Saudi Arabia).
    /// </summary>
    public static TimeZoneInfo FindZone(string id)
    {
        if (TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone)) return zone;
        if (TimeZoneInfo.TryConvertIanaIdToWindowsId(id, out var windowsId) && TimeZoneInfo.TryFindSystemTimeZoneById(windowsId, out zone)) return zone;
        if (id == "Asia/Qatar" && TimeZoneInfo.TryFindSystemTimeZoneById("Arab Standard Time", out zone)) return zone;
        throw new InvalidOperationException($"Time zone '{id}' was not found on this server. Set Certificates:TimeZone to \"Arab Standard Time\".");
    }

    /// <summary>Today in the school's time zone plus the offset (2 days by default).</summary>
    public static DateOnly IssueDateFor(DateTimeOffset now, TimeZoneInfo zone, int offsetDays)
    {
        var local = TimeZoneInfo.ConvertTime(now, zone);
        return DateOnly.FromDateTime(local.DateTime).AddDays(offsetDays);
    }

    /// <summary>"10 November 2026", as on the printed certificate.</summary>
    public static string FormatDate(DateOnly date) => date.ToString("d MMMM yyyy", DisplayCulture);

    /// <summary>Keeps digits only (staff sometimes paste QIDs with spaces or dashes).</summary>
    public static string NormalizeQatarId(string? value) =>
        new((value ?? "").Where(char.IsAsciiDigit).ToArray());

    /// <summary>A Qatar ID is exactly 11 digits.</summary>
    public static bool IsValidQatarId(string normalized) => normalized.Length == 11 && normalized.All(char.IsAsciiDigit);

    /// <summary>Trims, joins repeated spaces and upper-cases, matching the printed style.</summary>
    public static string NormalizeText(string? value) =>
        Spaces().Replace((value ?? "").Trim(), " ").ToUpperInvariant();

    /// <summary>Hides the middle of a QID on the public verify page: 299*****306.</summary>
    public static string MaskQatarId(string qid) =>
        qid.Length <= 6 ? new string('*', qid.Length) : qid[..3] + new string('*', qid.Length - 6) + qid[^3..];

    /// <summary>Random, unguessable code used in the QR link (no look-alike characters).</summary>
    public static string NewVerifyCode(int length = 16)
    {
        const string alphabet = "abcdefghjkmnpqrstuvwxyz23456789";
        var sb = new StringBuilder(length);
        for (var i = 0; i < length; i++) sb.Append(alphabet[RandomNumberGenerator.GetInt32(alphabet.Length)]);
        return sb.ToString();
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
