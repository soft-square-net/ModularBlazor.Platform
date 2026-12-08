using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Playwright;

namespace ReportingSpike.Html;

/// <summary>
/// HTML-to-PDF: Blazor's HtmlRenderer turns a Razor component into HTML (no web server or browser involved), and a
/// long-lived headless Chromium prints it. One browser per process, one page per render.
/// </summary>
public sealed class HtmlPdfRenderer : IReportRenderer, IAsyncDisposable
{
    readonly ServiceProvider services = new ServiceCollection().BuildServiceProvider();
    readonly string fontFaceCss = BuildFontFaceCss();
    IPlaywright? playwright;
    IBrowser? browser;

    public string Engine => "HTML + Chromium";
    public bool CanRender(ReportFormat format) => format is ReportFormat.Pdf or ReportFormat.Html;

    public async Task StartAsync()
    {
        playwright = await Playwright.CreateAsync();
        browser = await playwright.Chromium.LaunchAsync(new()
        {
            // Point at an existing Chromium (container images, on-premise servers) or let Playwright use its own download.
            ExecutablePath = Environment.GetEnvironmentVariable("SPIKE_CHROMIUM") is { Length: > 0 } p ? p : null,
            Args = ["--disable-dev-shm-usage"],
        });
    }

    public async Task<string> RenderHtmlAsync(Invoice invoice)
    {
        await using var html = new HtmlRenderer(services, NullLoggerFactory.Instance);
        return await html.Dispatcher.InvokeAsync(async () =>
        {
            var output = await html.RenderComponentAsync<InvoiceView>(ParameterView.FromDictionary(new Dictionary<string, object?>
            {
                [nameof(InvoiceView.Invoice)] = invoice,
                [nameof(InvoiceView.FontFaceCss)] = fontFaceCss,
            }));
            return output.ToHtmlString();
        });
    }

    public async Task<byte[]> PrintAsync(string html)
    {
        var context = await browser!.NewContextAsync(new() { JavaScriptEnabled = false });
        try
        {
            var page = await context.NewPageAsync();
            await page.SetContentAsync(html, new() { WaitUntil = WaitUntilState.Load });
            return await page.PdfAsync(new() { PreferCSSPageSize = true, PrintBackground = true, Tagged = true });
        }
        finally { await context.CloseAsync(); }
    }

    public async Task<RenderedReport> RenderAsync(ReportRequest request, CancellationToken ct = default)
    {
        var invoice = (Invoice)request.Model;
        var html = await RenderHtmlAsync(invoice);
        if (request.Format == ReportFormat.Html)
            return new RenderedReport(System.Text.Encoding.UTF8.GetBytes(html), "text/html", $"{invoice.Number}.html");
        return new RenderedReport(await PrintAsync(html), "application/pdf", $"{invoice.Number}.pdf");
    }

    static string BuildFontFaceCss()
    {
        var dir = Path.Combine(AppContext.BaseDirectory, "Fonts");
        string Face(string file, int weight) =>
            $"@font-face {{ font-family: \"Noto Naskh Arabic\"; font-weight: {weight}; " +
            $"src: url(data:font/ttf;base64,{Convert.ToBase64String(File.ReadAllBytes(Path.Combine(dir, file)))}) format(\"truetype\"); }}\n";
        return Face("NotoNaskhArabic-Regular.ttf", 400) + Face("NotoNaskhArabic-Bold.ttf", 700);
    }

    public async ValueTask DisposeAsync()
    {
        if (browser is not null) await browser.CloseAsync();
        playwright?.Dispose();
        await services.DisposeAsync();
    }
}
