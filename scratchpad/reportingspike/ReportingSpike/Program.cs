using System.Diagnostics;
using ReportingSpike;
using ReportingSpike.Html;
using ReportingSpike.QuestPdf;

// Usage: dotnet run -c Release -- [outputDir] [iterations]
var outDir = Path.GetFullPath(args.ElementAtOrDefault(0) ?? "out");
var iterations = int.TryParse(args.ElementAtOrDefault(1), out var n) ? n : 20;
Directory.CreateDirectory(outDir);

var samples = new[] { ("short", SampleInvoices.Short()), ("long", SampleInvoices.Long()) };
var results = new List<string>();
void Report(string line) { Console.WriteLine(line); results.Add(line); }

Report($"Runtime: .NET {Environment.Version}, {Environment.ProcessorCount} cores, {System.Runtime.InteropServices.RuntimeInformation.OSDescription}");
Report($"Iterations per measurement: {iterations}");

// ---------- QuestPDF ----------
var sw = Stopwatch.StartNew();
var quest = new QuestPdfRenderer();
var first = await quest.RenderAsync(new("sales.invoice", samples[0].Item2, ReportFormat.Pdf, "ar-EG"));
Report($"QuestPDF  cold start (font registration + first document): {sw.ElapsedMilliseconds} ms");

foreach (var (name, invoice) in samples)
{
    var r = await quest.RenderAsync(new("sales.invoice", invoice, ReportFormat.Pdf, "ar-EG"));
    await File.WriteAllBytesAsync(Path.Combine(outDir, $"questpdf-{name}.pdf"), r.Content);
    var t = await Time(iterations, () => quest.RenderAsync(new("sales.invoice", invoice, ReportFormat.Pdf, "ar-EG")));
    Report($"QuestPDF  {name,-5} ({invoice.Lines.Count,3} lines): {t:0.0} ms/doc, {r.Content.Length / 1024.0:0} KB");
}

// ---------- HTML + Chromium ----------
await using var html = new HtmlPdfRenderer();
sw.Restart();
await html.StartAsync();
await html.RenderAsync(new("sales.invoice", samples[0].Item2, ReportFormat.Pdf, "ar-EG"));
Report($"Chromium  cold start (Playwright driver + browser launch + first document): {sw.ElapsedMilliseconds} ms");

foreach (var (name, invoice) in samples)
{
    var markup = await html.RenderHtmlAsync(invoice);
    await File.WriteAllTextAsync(Path.Combine(outDir, $"html-{name}.html"), markup);
    var pdf = await html.PrintAsync(markup);
    await File.WriteAllBytesAsync(Path.Combine(outDir, $"html-{name}.pdf"), pdf);
    var tHtml = await Time(iterations, () => html.RenderHtmlAsync(invoice));
    var tPdf = await Time(iterations, () => html.PrintAsync(markup));
    Report($"Chromium  {name,-5} ({invoice.Lines.Count,3} lines): {tHtml + tPdf:0.0} ms/doc (Razor {tHtml:0.0} + print {tPdf:0.0}), {pdf.Length / 1024.0:0} KB");
}

// ---------- Throughput under concurrency (what a SaaS batch run looks like) ----------
foreach (var parallel in new[] { 1, 4 })
{
    var docs = iterations * 2;
    var q = await Throughput(docs, parallel, () => quest.RenderAsync(new("sales.invoice", samples[0].Item2, ReportFormat.Pdf, "ar-EG")));
    var h = await Throughput(docs, parallel, () => html.RenderAsync(new("sales.invoice", samples[0].Item2, ReportFormat.Pdf, "ar-EG")));
    Report($"Throughput, short invoice, {parallel} in parallel: QuestPDF {q:0.0} docs/s, Chromium {h:0.0} docs/s");
}

GC.Collect();
var managed = Process.GetCurrentProcess().WorkingSet64 / 1024 / 1024;
var chromium = Process.GetProcesses()
    .Where(p => { try { return p.ProcessName.Contains("chrom", StringComparison.OrdinalIgnoreCase) || p.ProcessName.Contains("headless", StringComparison.OrdinalIgnoreCase); } catch { return false; } })
    .Sum(p => { try { return p.WorkingSet64; } catch { return 0; } }) / 1024 / 1024;
Report($"Memory: .NET process {managed} MB (both engines loaded); Chromium processes {chromium} MB");

await File.WriteAllLinesAsync(Path.Combine(outDir, "results.txt"), results);
Console.WriteLine($"Output: {outDir}");

static async Task<double> Time(int count, Func<Task> work)
{
    await work(); // warm-up
    var sw = Stopwatch.StartNew();
    for (var i = 0; i < count; i++) await work();
    return sw.Elapsed.TotalMilliseconds / count;
}

static async Task<double> Throughput(int docs, int parallel, Func<Task> work)
{
    var sw = Stopwatch.StartNew();
    await Parallel.ForAsync(0, docs, new ParallelOptions { MaxDegreeOfParallelism = parallel }, async (_, _) => await work());
    return docs / sw.Elapsed.TotalSeconds;
}
