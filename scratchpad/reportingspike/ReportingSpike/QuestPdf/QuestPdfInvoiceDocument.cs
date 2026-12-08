using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace ReportingSpike.QuestPdf;

/// <summary>The invoice as a QuestPDF document: code-first layout, RTL with ContentFromRightToLeft.</summary>
public sealed class QuestPdfInvoiceDocument(Invoice invoice) : IDocument
{
    const string Font = "Noto Naskh Arabic";
    static readonly string Accent = "#7a1f1f";

    public DocumentMetadata GetMetadata() => new() { Title = $"فاتورة ضريبية {invoice.Number}", Language = "ar-EG" };

    public void Compose(IDocumentContainer container) => container.Page(page =>
    {
        page.Size(PageSizes.A4);
        page.Margin(1.5f, Unit.Centimetre);
        page.ContentFromRightToLeft();
        page.DefaultTextStyle(x => x.FontFamily(Font).FontSize(9.5f));

        page.Header().Element(Header);
        page.Content().PaddingVertical(10).Element(Content);
        page.Footer().AlignCenter().Text(t =>
        {
            t.DefaultTextStyle(x => x.FontSize(8).FontColor(Colors.Grey.Darken1));
            t.Span("صفحة ");
            t.CurrentPageNumber().Format(n => invoice.N(n ?? 0));
            t.Span(" من ");
            t.TotalPages().Format(n => invoice.N(n ?? 0));
            t.Span($"  ·  {invoice.Number}");
        });
    });

    void Header(IContainer c) => c.Column(col =>
    {
        col.Item().Row(row =>
        {
            row.RelativeItem().Column(s =>
            {
                s.Item().Text(invoice.Seller.Name).FontSize(14).Bold().FontColor(Accent);
                s.Item().Text(invoice.Seller.Address).FontSize(8.5f);
                s.Item().Text($"رقم التسجيل الضريبي: {invoice.N(invoice.Seller.TaxId)}").FontSize(8.5f);
                if (invoice.Seller.Phone is { } p) s.Item().Text(t => { t.Span("هاتف: ").FontSize(8.5f); t.Span(p).FontSize(8.5f); });
            });
            row.ConstantItem(150).Border(1).BorderColor(Accent).Padding(6).Column(s =>
            {
                s.Item().AlignCenter().Text("فاتورة ضريبية").FontSize(15).Bold().FontColor(Accent);
                s.Item().AlignCenter().Text("Tax Invoice").FontSize(8).FontColor(Colors.Grey.Darken1);
                s.Item().PaddingTop(4).Text($"رقم: {invoice.Number}");
                s.Item().Text($"التاريخ: {invoice.Date(invoice.IssueDate)}");
                s.Item().Text($"الاستحقاق: {invoice.Date(invoice.DueDate)}");
            });
        });
        col.Item().PaddingTop(6).LineHorizontal(1.5f).LineColor(Accent);
    });

    void Content(IContainer c) => c.Column(col =>
    {
        col.Spacing(8);
        col.Item().Background(Colors.Grey.Lighten4).Padding(6).Column(b =>
        {
            b.Item().Text("فاتورة إلى").Bold().FontColor(Accent);
            b.Item().Text(invoice.Buyer.Name).Bold();
            b.Item().Text(invoice.Buyer.Address);
            b.Item().Text($"رقم التسجيل الضريبي: {invoice.N(invoice.Buyer.TaxId)}");
        });

        col.Item().Table(table =>
        {
            table.ColumnsDefinition(cd =>
            {
                cd.ConstantColumn(24);   // #
                cd.ConstantColumn(78);   // code
                cd.RelativeColumn(4);    // description
                cd.ConstantColumn(38);   // qty
                cd.ConstantColumn(48);   // unit
                cd.ConstantColumn(62);   // price
                cd.ConstantColumn(34);   // discount
                cd.ConstantColumn(72);   // net
            });
            table.Header(h =>
            {
                foreach (var title in new[] { "م", "الكود", "البيان", "الكمية", "الوحدة", "سعر الوحدة", "خصم", "الصافي" })
                    h.Cell().Background(Accent).PaddingVertical(4).PaddingHorizontal(3).Text(title).FontColor(Colors.White).Bold().FontSize(8.5f);
            });
            for (var i = 0; i < invoice.Lines.Count; i++)
            {
                var l = invoice.Lines[i];
                var bg = i % 2 == 0 ? Colors.White : Colors.Grey.Lighten5;
                IContainer Cell(IContainer x) => x.Background(bg).BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(3).PaddingHorizontal(3);
                table.Cell().Element(Cell).Text(invoice.N(i + 1));
                table.Cell().Element(Cell).Text(l.Code).FontSize(7.5f);
                table.Cell().Element(Cell).Text(l.Description);
                table.Cell().Element(Cell).Text(invoice.Qty(l.Quantity));
                table.Cell().Element(Cell).Text(l.Unit);
                table.Cell().Element(Cell).AlignLeft().Text(invoice.Money(l.UnitPrice));
                table.Cell().Element(Cell).Text(l.DiscountPercent == 0 ? "-" : invoice.N(l.DiscountPercent) + "٪");
                table.Cell().Element(Cell).AlignLeft().Text(invoice.Money(l.Net));
            }
        });

        col.Item().ShowEntire().Row(row =>
        {
            row.RelativeItem().PaddingLeft(12).Column(n =>
            {
                n.Item().Text("ملاحظات").Bold().FontColor(Accent);
                n.Item().Text(invoice.Notes).FontSize(8.5f);
            });
            row.ConstantItem(210).Column(t =>
            {
                void Line(string label, decimal value, bool strong = false) => t.Item()
                    .BorderBottom(0.5f).BorderColor(Colors.Grey.Lighten2).PaddingVertical(3).Row(r =>
                    {
                        var a = r.RelativeItem().Text(label); if (strong) a.Bold();
                        var b = r.AutoItem().Text($"{invoice.Money(value)} {invoice.Currency}"); if (strong) b.Bold().FontColor(Accent);
                    });
                Line("الإجمالي قبل الضريبة", invoice.Subtotal);
                Line($"ضريبة القيمة المضافة {invoice.N(invoice.VatPercent)}٪", invoice.Vat);
                Line("الإجمالي المستحق", invoice.Total, strong: true);
            });
        });
    });
}

public sealed class QuestPdfRenderer : IReportRenderer
{
    static QuestPdfRenderer()
    {
        // Community licence for the spike only; production needs Professional/Enterprise (see the design doc).
        QuestPDF.Settings.License = LicenseType.Community;
        // Ship fonts with the app: servers and containers rarely have Arabic fonts installed.
        var fonts = Path.Combine(AppContext.BaseDirectory, "Fonts");
        foreach (var file in Directory.EnumerateFiles(fonts, "*.ttf"))
            using (var s = File.OpenRead(file)) QuestPDF.Drawing.FontManager.RegisterFontFromStream(s);
        QuestPDF.Settings.UseSystemFonts = false;
    }

    public string Engine => "QuestPDF";
    public bool CanRender(ReportFormat format) => format == ReportFormat.Pdf;

    public Task<RenderedReport> RenderAsync(ReportRequest request, CancellationToken ct = default)
    {
        var invoice = (Invoice)request.Model;
        var bytes = new QuestPdfInvoiceDocument(invoice).GeneratePdf();
        return Task.FromResult(new RenderedReport(bytes, "application/pdf", $"{invoice.Number}.pdf"));
    }
}
