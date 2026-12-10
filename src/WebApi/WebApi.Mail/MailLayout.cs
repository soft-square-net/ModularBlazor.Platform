using System.Globalization;
using System.Net;
using System.Text;

namespace soft.square.net.WebApi.Mail;

/// <summary>What one message says: the parts <see cref="MailLayout"/> lays out.</summary>
/// <param name="Title">The heading (also the HTML title).</param>
/// <param name="Paragraphs">The body, one entry per paragraph, plain text.</param>
/// <param name="ButtonText">The button's label; with <paramref name="Url"/>, or no button.</param>
/// <param name="Url">Where the button goes (shown as text too, for readers that block buttons).</param>
/// <param name="Notes">Small print under the button.</param>
/// <param name="Brand">Who sends it, shown above the title and in the footer (a tenant's name); null: nothing.</param>
/// <param name="Accent">The colour of the brand line and the button, <c>#rrggbb</c>; null or anything else: the platform's.</param>
/// <param name="Footer">Plain text at the foot (a tenant's address, why members get mail); null: none.</param>
public sealed record MailBody(string Title, IReadOnlyList<string> Paragraphs, string? ButtonText = null, string? Url = null,
    IReadOnlyList<string>? Notes = null, string? Brand = null, string? Accent = null, string? Footer = null);

/// <summary>
/// The look of the platform's emails: a short title, paragraphs, at most one button and a footer, in the reader's
/// language and direction (Arabic: right to left). Inline styles only, since mail clients drop style sheets; a
/// plain-text copy goes with every message. Every text is HTML-encoded: callers pass plain text.
/// </summary>
public static partial class MailLayout
{
    public const string DefaultAccent = "#594ae2";

    /// <summary>Whether <paramref name="value"/> is a colour the layout uses: <c>#rrggbb</c>.</summary>
    public static bool IsColor(string? value) => value is not null && ColorPattern().IsMatch(value);

    [System.Text.RegularExpressions.GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial System.Text.RegularExpressions.Regex ColorPattern();

    public static (string Html, string Text) Render(string title, IEnumerable<string> paragraphs, string buttonText, string url,
        IEnumerable<string> notes, CultureInfo culture) =>
        Render(new MailBody(title, paragraphs.ToList(), buttonText, url, notes.ToList()), culture);

    /// <summary>
    /// HTML for a small-print note: the text encoded, and every <c>http(s)://</c> address in it made a link (a note such as "unsubscribe at
    /// any time: https://…" is otherwise plain text in the HTML part). Trailing punctuation stays outside the link.
    /// </summary>
    internal static string Linkify(string note, string accent)
    {
        var html = new StringBuilder();
        var last = 0;
        foreach (System.Text.RegularExpressions.Match m in NoteUrl.Matches(note))
        {
            var url = m.Value.TrimEnd('.', ',', ';', ':', ')', '!', '?');
            html.Append(WebUtility.HtmlEncode(note[last..m.Index]));
            html.Append($"<a href=\"{WebUtility.HtmlEncode(url)}\" style=\"color:{accent}\">{WebUtility.HtmlEncode(url)}</a>");
            last = m.Index + url.Length;
        }
        html.Append(WebUtility.HtmlEncode(note[last..]));
        return html.ToString();
    }

    private static readonly System.Text.RegularExpressions.Regex NoteUrl = new(@"https?://[^\s<>""]+", System.Text.RegularExpressions.RegexOptions.Compiled);

    public static (string Html, string Text) Render(MailBody body, CultureInfo culture)
    {
        var rtl = culture.TextInfo.IsRightToLeft;
        var dir = rtl ? "rtl" : "ltr";
        var align = rtl ? "right" : "left";
        var small = body.Notes ?? [];
        var button = !string.IsNullOrWhiteSpace(body.ButtonText) && !string.IsNullOrWhiteSpace(body.Url);
        var accent = IsColor(body.Accent) ? body.Accent! : DefaultAccent;
        var footer = string.IsNullOrWhiteSpace(body.Footer) ? null : body.Footer.Trim();
        static string E(string s) => WebUtility.HtmlEncode(s);

        var html = new StringBuilder();
        html.Append($"<!DOCTYPE html><html lang=\"{E(culture.TwoLetterISOLanguageName)}\" dir=\"{dir}\"><head><meta charset=\"utf-8\">");
        html.Append($"<meta name=\"viewport\" content=\"width=device-width\"><title>{E(body.Title)}</title></head>");
        html.Append("<body style=\"margin:0;padding:24px;background:#f4f5f7;font-family:Segoe UI,Tahoma,Arial,sans-serif;color:#1f2328\">");
        html.Append($"<div dir=\"{dir}\" style=\"max-width:560px;margin:0 auto;background:#ffffff;border-radius:8px;padding:28px;text-align:{align}\">");
        if (!string.IsNullOrWhiteSpace(body.Brand))
            html.Append($"<p style=\"font-size:13px;color:{accent};font-weight:600;margin:0 0 8px\">{E(body.Brand)}</p>");
        html.Append($"<h1 style=\"font-size:20px;margin:0 0 16px\">{E(body.Title)}</h1>");
        foreach (var p in body.Paragraphs) html.Append($"<p style=\"font-size:15px;line-height:1.6;margin:0 0 12px;white-space:pre-line\">{E(p)}</p>");
        if (button)
        {
            html.Append($"<p style=\"margin:24px 0\"><a href=\"{E(body.Url!)}\" style=\"display:inline-block;background:{accent};color:#ffffff;text-decoration:none;padding:12px 22px;border-radius:6px;font-size:15px\">{E(body.ButtonText!)}</a></p>");
            html.Append($"<p style=\"font-size:13px;color:#57606a;margin:0 0 12px;word-break:break-all\" dir=\"ltr\">{E(body.Url!)}</p>");
        }
        foreach (var n in small) html.Append($"<p style=\"font-size:13px;color:#57606a;line-height:1.5;margin:0 0 8px\">{Linkify(n, accent)}</p>");
        if (!string.IsNullOrWhiteSpace(body.Brand) || footer is not null)
        {
            html.Append("<div style=\"font-size:12px;color:#8c959f;border-top:1px solid #eaeef2;padding-top:12px;margin:20px 0 0\">");
            if (!string.IsNullOrWhiteSpace(body.Brand)) html.Append($"<p style=\"margin:0 0 4px\">{E(body.Brand)}</p>");
            if (footer is not null) html.Append($"<p style=\"margin:0;white-space:pre-line\">{E(footer)}</p>");
            html.Append("</div>");
        }
        html.Append("</div></body></html>");

        var text = new StringBuilder();
        if (!string.IsNullOrWhiteSpace(body.Brand)) text.AppendLine(body.Brand);
        text.AppendLine(body.Title).AppendLine();
        foreach (var p in body.Paragraphs) text.AppendLine(p).AppendLine();
        if (button) text.AppendLine($"{body.ButtonText}: {body.Url}").AppendLine();
        foreach (var n in small) text.AppendLine(n);
        if (footer is not null) text.AppendLine().AppendLine("--").AppendLine(footer);
        return (html.ToString(), text.ToString());
    }
}
