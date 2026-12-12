using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

namespace Certificates.Web.Services;

/// <summary>Settings from the "Certificates" section of appsettings.</summary>
public sealed class CertificateOptions
{
    public const string Section = "Certificates";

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

/// <summary>How a branch builds its certificate numbers (stored in <see cref="Data.Branch.NumberStyle"/>).</summary>
public static class NumberStyles
{
    /// <summary>Prefix + 6 digits, one running series for the branch: RDSC000025.</summary>
    public const string Plain = "Plain";

    /// <summary>Prefix / course code / year of the certificate date / letter + 4 digits: DDA/DRTP/2026/A0001.</summary>
    public const string Coded = "Coded";

    public static bool IsKnown(string? style) => style is Plain or Coded;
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

    /// <summary>"10 Nov 2026", for the narrow training-period boxes.</summary>
    public static string FormatShortDate(DateOnly date) => date.ToString("d MMM yyyy", DisplayCulture);

    /// <summary>
    /// The training period must be filled in, start on or before it ends, and end on or before the certificate date.
    /// Returns an error message, or null when it is fine.
    /// </summary>
    public static string? CheckTrainingPeriod(DateOnly? from, DateOnly? to, DateOnly issueDate)
    {
        if (from is null || to is null) return "Enter the training period (from and to).";
        if (from < new DateOnly(2000, 1, 1)) return "The training start date is too far in the past.";
        if (from > to) return "The training cannot end before it starts.";
        if (to > issueDate) return $"The training must end on or before the certificate date ({FormatDate(issueDate)}).";
        return null;
    }

    /// <summary>
    /// Reads a date typed by staff in Excel: real Excel dates, or text such as 07/12/2026, 7-12-2026, 2026-12-07,
    /// 7 Dec 2026. Day comes before month (as in Qatar). Returns null when it isn't a date.
    /// </summary>
    public static DateOnly? ParseDate(string? text)
    {
        var s = (text ?? "").Trim();
        if (s.Length == 0) return null;
        string[] formats =
        [
            "d/M/yyyy", "d-M-yyyy", "d.M.yyyy", "yyyy-M-d", "yyyy/M/d", "d/M/yy", "d-M-yy",
            "d MMM yyyy", "d MMMM yyyy", "d-MMM-yyyy", "d-MMM-yy", "dd MMM yyyy", "d/M/yyyy H:mm", "d/M/yyyy H:mm:ss",
            "yyyy-MM-ddTHH:mm:ss", "yyyy-MM-dd HH:mm:ss",
        ];
        return DateTime.TryParseExact(s, formats, DisplayCulture, DateTimeStyles.AllowWhiteSpaces, out var d)
            ? DateOnly.FromDateTime(d) : null;
    }

    /// <summary>Keeps digits only (staff sometimes paste QIDs with spaces or dashes).</summary>
    public static string NormalizeQatarId(string? value) =>
        new((value ?? "").Where(char.IsAsciiDigit).ToArray());

    /// <summary>A Qatar ID is exactly 11 digits.</summary>
    public static bool IsValidQatarId(string normalized) => normalized.Length == 11 && normalized.All(char.IsAsciiDigit);

    /// <summary>Trims, joins repeated spaces and upper-cases, matching the printed style.</summary>
    public static string NormalizeText(string? value) =>
        Spaces().Replace((value ?? "").Trim(), " ").ToUpperInvariant();

    /// <summary>Trims and joins repeated spaces (Arabic has no capitals).</summary>
    public static string NormalizeArabicName(string? value) => Spaces().Replace((value ?? "").Trim(), " ");

    /// <summary>
    /// The student's name in Arabic (optional on certificates: check it only when given): Arabic letters (no English letters), at most 150 characters.
    /// Returns an error message, or null when it is fine. Expects the value already normalized.
    /// </summary>
    public static string? CheckArabicName(string? value)
    {
        var s = value ?? "";
        if (s.Length == 0) return "Enter the name in Arabic.";
        if (s.Length > 150) return "The Arabic name is longer than 150 characters.";
        if (!s.Any(IsArabicLetter) || s.Any(char.IsAsciiLetter)) return "Type the name in Arabic letters.";
        return null;
    }

    private static bool IsArabicLetter(char c) => c is (>= 'ؠ' and <= 'ي') or (>= 'ٮ' and <= 'ۓ') or (>= 'ۺ' and <= 'ۼ');

    /// <summary>A branch's number prefix: 2 to 10 capital letters or digits, starting with a letter (e.g. RDSC).</summary>
    public static bool IsValidPrefix(string? prefix) =>
        prefix is { Length: >= 2 and <= 10 } && char.IsAsciiLetterUpper(prefix[0]) && prefix.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c));

    /// <summary>
    /// Longest course code (DRTP). Prefix 10 + code 8 + year + letter/4 digits + three slashes = 30, the most a
    /// certificate number can hold.
    /// </summary>
    public const int MaxCourseCodeLength = 8;

    /// <summary>Numbers per letter in course-code numbering: A0001 … A9999, then B0001.</summary>
    public const int CodedPerLetter = 9999;

    /// <summary>Last number of a year's series: Z9999.</summary>
    public const int MaxCodedSequence = 26 * CodedPerLetter;

    /// <summary>A course code: 2 to 8 capital letters or digits, starting with a letter (e.g. DRTP).</summary>
    public static bool IsValidCourseCode(string? code) =>
        code is { Length: >= 2 and <= MaxCourseCodeLength } && char.IsAsciiLetterUpper(code[0]) && code.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c));

    /// <summary>The letter-and-digits part: 1 → A0001, 9999 → A9999, 10000 → B0001.</summary>
    public static string FormatCodedSequence(int sequence)
    {
        if (sequence is < 1 or > MaxCodedSequence) throw new ArgumentOutOfRangeException(nameof(sequence));
        var letter = (char)('A' + (sequence - 1) / CodedPerLetter);
        var digits = (sequence - 1) % CodedPerLetter + 1;
        return letter + digits.ToString("D4", CultureInfo.InvariantCulture);
    }

    /// <summary>Number in course-code style: DDA/DRTP/2026/A0001.</summary>
    public static string FormatCodedNumber(string prefix, string code, int year, int sequence) =>
        $"{prefix}/{code}/{year.ToString(CultureInfo.InvariantCulture)}/{FormatCodedSequence(sequence)}";

    /// <summary>
    /// Reads "A0150" (or "a150", "B0001") back to its place in the series; null when it isn't one. Used when an admin
    /// continues a series and to find the last one used.
    /// </summary>
    public static int? ParseCodedSequence(string? text)
    {
        var s = (text ?? "").Trim().ToUpperInvariant();
        if (s.Length < 2 || !char.IsAsciiLetterUpper(s[0]) || s.Length > 5 || !s[1..].All(char.IsAsciiDigit)) return null;
        var digits = int.Parse(s[1..], CultureInfo.InvariantCulture);
        if (digits is < 1 or > CodedPerLetter) return null;
        return (s[0] - 'A') * CodedPerLetter + digits;
    }

    /// <summary>A file name made from a certificate number and name: characters Windows doesn't allow (the / of
    /// DDA/DRTP/2026/A0001) become a dash.</summary>
    public static string SafeFileName(string name)
    {
        var bad = Path.GetInvalidFileNameChars();
        return new string(name.Select(c => bad.Contains(c) ? '-' : c).ToArray());
    }

    /// <summary>How many detail lines a certificate type may have (the Dallah design has room for two).</summary>
    public const int MaxDetailLines = 2;

    /// <summary>Detail lines as typed: spaces tidied, empty lines dropped, one line per row; null when nothing is left.</summary>
    public static string? NormalizeLines(string? text)
    {
        var lines = (text ?? "").Split('\n')
            .Select(l => Regex.Replace(l, @"\s+", " ").Trim())
            .Where(l => l.Length > 0)
            .ToList();
        return lines.Count == 0 ? null : string.Join("\n", lines);
    }

    public static int LineCount(string? text) => string.IsNullOrEmpty(text) ? 0 : text.Split('\n').Length;

    public static string[] Lines(string? text) => string.IsNullOrEmpty(text) ? [] : text.Split('\n');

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
