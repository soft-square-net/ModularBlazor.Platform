namespace ReportingSpike;

// The shape the Reporting module would expose (see the design doc). The spike implements IReportRenderer twice.

public enum ReportFormat { Pdf, Xlsx, Docx, Html }

/// <summary>What to render: a template (by key and version, possibly a tenant override) and its data.</summary>
/// <param name="TemplateKey">e.g. "sales.invoice"; a module registers it, a tenant may override its look.</param>
/// <param name="Culture">"ar-EG": text direction, digits and formats follow it.</param>
public sealed record ReportRequest(string TemplateKey, object Model, ReportFormat Format, string Culture);

public sealed record RenderedReport(byte[] Content, string ContentType, string FileName);

/// <summary>One rendering engine (QuestPDF, Chromium, ClosedXML, Open XML...). The module picks one per template.</summary>
public interface IReportRenderer
{
    string Engine { get; }
    bool CanRender(ReportFormat format);
    Task<RenderedReport> RenderAsync(ReportRequest request, CancellationToken ct = default);
}
