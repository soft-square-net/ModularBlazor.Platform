using System.Globalization;
using System.Net;
using System.Text;

namespace soft.square.net.WebApi.Identity.Server.Mail;

/// <summary>
/// The look of the service's emails: a short title, paragraphs, one button and a footer, in the reader's language and
/// direction (Arabic: right to left). Inline styles only, since mail clients drop style sheets; a plain-text copy
/// goes with every message.
/// </summary>
public static class MailLayout
{
    public static (string Html, string Text) Render(string title, IEnumerable<string> paragraphs, string buttonText, string url,
        IEnumerable<string> notes, CultureInfo culture)
    {
        var rtl = culture.TextInfo.IsRightToLeft;
        var dir = rtl ? "rtl" : "ltr";
        var align = rtl ? "right" : "left";
        var lines = paragraphs.ToList();
        var small = notes.ToList();
        static string E(string s) => WebUtility.HtmlEncode(s);

        var html = new StringBuilder();
        html.Append($"<!DOCTYPE html><html lang=\"{E(culture.TwoLetterISOLanguageName)}\" dir=\"{dir}\"><head><meta charset=\"utf-8\">");
        html.Append($"<meta name=\"viewport\" content=\"width=device-width\"><title>{E(title)}</title></head>");
        html.Append("<body style=\"margin:0;padding:24px;background:#f4f5f7;font-family:Segoe UI,Tahoma,Arial,sans-serif;color:#1f2328\">");
        html.Append($"<div dir=\"{dir}\" style=\"max-width:560px;margin:0 auto;background:#ffffff;border-radius:8px;padding:28px;text-align:{align}\">");
        html.Append($"<h1 style=\"font-size:20px;margin:0 0 16px\">{E(title)}</h1>");
        foreach (var p in lines) html.Append($"<p style=\"font-size:15px;line-height:1.6;margin:0 0 12px\">{E(p)}</p>");
        html.Append($"<p style=\"margin:24px 0\"><a href=\"{E(url)}\" style=\"display:inline-block;background:#594ae2;color:#ffffff;text-decoration:none;padding:12px 22px;border-radius:6px;font-size:15px\">{E(buttonText)}</a></p>");
        html.Append($"<p style=\"font-size:13px;color:#57606a;margin:0 0 12px;word-break:break-all\" dir=\"ltr\">{E(url)}</p>");
        foreach (var n in small) html.Append($"<p style=\"font-size:13px;color:#57606a;line-height:1.5;margin:0 0 8px\">{E(n)}</p>");
        html.Append("</div></body></html>");

        var text = new StringBuilder();
        text.AppendLine(title).AppendLine();
        foreach (var p in lines) text.AppendLine(p).AppendLine();
        text.AppendLine($"{buttonText}: {url}").AppendLine();
        foreach (var n in small) text.AppendLine(n);
        return (html.ToString(), text.ToString());
    }
}
