using System.Net;
using System.Net.Mail;
using System.Text;
using Certificates.Web.Data;

namespace Certificates.Web.Services.Mail;

/// <summary>The email text (English + Arabic) and address checks.</summary>
public static class CertificateEmail
{
    public const int MaxListed = 25;

    /// <summary>A normal address like name@company.com (one address, no display name).</summary>
    public static bool IsValidAddress(string? value)
    {
        var v = (value ?? "").Trim();
        if (v.Length is 0 or > 254 || v.Contains(' ') || v.Contains(',') || v.Contains(';')) return false;
        if (!MailAddress.TryCreate(v, out var a) || a.Address != v) return false;
        var at = v.LastIndexOf('@');
        return at > 0 && v.IndexOf('.', at) > at + 1 && !v.EndsWith('.');
    }

    public static string Normalize(string value) => value.Trim().ToLowerInvariant();

    /// <summary>Subject line, with the name of the branch that issued the certificates.</summary>
    public static string Subject(Branch branch, int count) => count == 1
        ? $"Your certificate from {branch.NameEn}"
        : $"{count} certificates from {branch.NameEn}";

    /// <summary>HTML email (branch name at the top) with a button to the certificates and a list of who is included.</summary>
    public static string Html(Branch branch, IReadOnlyList<Certificate> certificates, string link, string? contactText)
    {
        string E(string s) => WebUtility.HtmlEncode(s);
        var count = certificates.Count;
        var sb = new StringBuilder();
        sb.Append($"""
            <!DOCTYPE html><html><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1"></head>
            <body style="margin:0;padding:0;background:#f4efeb;font-family:Segoe UI,Arial,sans-serif;color:#1f2328">
            <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="background:#f4efeb;padding:24px 0"><tr><td align="center">
            <table role="presentation" width="600" cellpadding="0" cellspacing="0" style="max-width:600px;width:100%;background:#ffffff;border-radius:14px;overflow:hidden">
            <tr><td style="background:#6a1a33;padding:22px 28px;color:#ffffff">
              <div style="font-size:20px;font-weight:600">{E(branch.NameEn)}</div>
              <div style="font-size:14px;color:#f3d6df" dir="rtl">{E(branch.NameAr)}</div>
            </td></tr>
            <tr><td style="height:5px;background:#f07a26"></td></tr>
            <tr><td style="padding:26px 28px">
            """);

        if (count == 1)
        {
            var c = certificates[0];
            sb.Append($"""
                <p style="margin:0 0 12px;font-size:16px">Dear {E(c.PersonName)},</p>
                <p style="margin:0 0 12px;font-size:15px;line-height:1.5">Congratulations! Your certificate for <b>{E(c.CourseNameEn)}</b> is ready.
                Use the button below to view it and download it as a PDF.</p>
                <p dir="rtl" style="margin:0 0 18px;font-size:15px;line-height:1.7;text-align:right">تهانينا! شهادتك في <b>{E(c.CourseNameAr)}</b> جاهزة. اضغط الزر أدناه لعرضها وتحميلها بصيغة PDF.</p>
                """);
        }
        else
        {
            sb.Append($"""
                <p style="margin:0 0 12px;font-size:16px">Dear Sir / Madam,</p>
                <p style="margin:0 0 12px;font-size:15px;line-height:1.5">Please find <b>{count} certificates</b> from {E(branch.NameEn)}.
                Use the button below to view them and download them as PDF.</p>
                <p dir="rtl" style="margin:0 0 18px;font-size:15px;line-height:1.7;text-align:right">إليكم الشهادات الصادرة من {E(branch.NameAr)} (عدد الشهادات: <b>{count}</b>). اضغط الزر أدناه لعرضها وتحميلها بصيغة PDF.</p>
                """);
        }

        var button = count == 1 ? "View &amp; download certificate" : "View &amp; download certificates";
        sb.Append($"""
            <table role="presentation" cellpadding="0" cellspacing="0" style="margin:6px 0 22px"><tr><td style="background:#f07a26;border-radius:10px">
              <a href="{E(link)}" style="display:inline-block;padding:13px 26px;color:#ffffff;font-weight:600;font-size:15px;text-decoration:none">{button}</a>
            </td></tr></table>
            """);

        sb.Append("""<table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="border-collapse:collapse;font-size:13px">""");
        sb.Append("""<tr><td style="padding:7px 8px;background:#f7f2ef;color:#8b7f78;font-weight:600">Certificate No</td><td style="padding:7px 8px;background:#f7f2ef;color:#8b7f78;font-weight:600">Name</td><td style="padding:7px 8px;background:#f7f2ef;color:#8b7f78;font-weight:600">Certificate</td></tr>""");
        foreach (var c in certificates.Take(MaxListed))
        {
            sb.Append($"""<tr><td style="padding:7px 8px;border-bottom:1px solid #eee;color:#6a1a33;font-weight:600;white-space:nowrap">{E(c.Number)}</td><td style="padding:7px 8px;border-bottom:1px solid #eee">{E(c.PersonName)}</td><td style="padding:7px 8px;border-bottom:1px solid #eee">{E(c.CourseNameEn)}</td></tr>""");
        }
        if (count > MaxListed)
            sb.Append($"""<tr><td colspan="3" style="padding:8px;color:#6b7280">… and {count - MaxListed} more (all of them are on the page behind the button)</td></tr>""");
        sb.Append("</table>");

        sb.Append($"""
            <p style="margin:22px 0 0;font-size:12px;color:#6b7280;line-height:1.5">If the button doesn't work, copy this link into your browser:<br><a href="{E(link)}" style="color:#6a1a33;word-break:break-all">{E(link)}</a></p>
            <p style="margin:12px 0 0;font-size:12px;color:#6b7280">This email was sent from an address that can't receive replies.{(string.IsNullOrWhiteSpace(contactText) ? "" : " " + E(contactText))}</p>
            </td></tr>
            <tr><td style="height:5px;background:#6a1a33"></td></tr>
            </table></td></tr></table></body></html>
            """);
        return sb.ToString();
    }
}
