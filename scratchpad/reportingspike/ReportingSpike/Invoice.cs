using System.Globalization;

namespace ReportingSpike;

public enum DigitStyle { Latin, ArabicIndic }

public sealed record Party(string Name, string Address, string TaxId, string? Phone = null);

public sealed record InvoiceLine(string Code, string Description, decimal Quantity, string Unit, decimal UnitPrice, decimal DiscountPercent)
{
    public decimal Net => Math.Round(Quantity * UnitPrice * (1 - DiscountPercent / 100m), 2);
}

public sealed record Invoice(
    string Number, DateOnly IssueDate, DateOnly DueDate, Party Seller, Party Buyer,
    IReadOnlyList<InvoiceLine> Lines, decimal VatPercent, string Currency, string Notes, DigitStyle Digits)
{
    public decimal Subtotal => Lines.Sum(l => l.Net);
    public decimal Vat => Math.Round(Subtotal * VatPercent / 100m, 2);
    public decimal Total => Subtotal + Vat;

    // Formatting lives with the model so both renderers print exactly the same strings.
    public string Money(decimal value) => Digitize(value.ToString("#,##0.00", CultureInfo.InvariantCulture));
    public string Qty(decimal value) => Digitize(value.ToString("0.##", CultureInfo.InvariantCulture));
    public string Date(DateOnly value) => Digitize(value.ToString("yyyy/MM/dd", CultureInfo.InvariantCulture));
    public string N(object value) => Digitize(Convert.ToString(value, CultureInfo.InvariantCulture) ?? "");

    /// <summary>.NET's ar-EG culture formats with Latin digits; Arabic-Indic digits (٠١٢٣) need an explicit mapping.</summary>
    public string Digitize(string s)
    {
        if (Digits == DigitStyle.Latin) return s;
        return string.Create(s.Length, s, (span, src) =>
        {
            for (var i = 0; i < src.Length; i++)
            {
                var c = src[i];
                span[i] = c switch
                {
                    >= '0' and <= '9' => (char)('٠' + (c - '0')),
                    ',' => '٬', // Arabic thousands separator
                    '.' => '٫', // Arabic decimal separator
                    _ => c,
                };
            }
        });
    }
}

public static class SampleInvoices
{
    /// <summary>
    /// Wraps a left-to-right run (phone, IBAN, "Co.", ".NET") in Unicode isolates (LRI ... PDI). Without them the bidi
    /// algorithm moves trailing punctuation and leading "+"/"." to the wrong side inside an Arabic paragraph, in both
    /// engines. HTML's &lt;bdi&gt; is not enough for strings with no strong letter (a phone number): it needs dir="ltr".
    /// </summary>
    public static string Ltr(string s) => "\u2066" + s + "\u2069";

    static readonly Party Seller = new(
        "دار النشر التجريبية للصحافة والطباعة",
        "٦ شارع الصحافة، بولاق، القاهرة، جمهورية مصر العربية",
        "100-200-300",
        Ltr("+20 2 0000 0000"));

    static readonly Party Buyer = new(
        $"شركة المثال للتجارة والتوزيع ({Ltr("Example Trading Co.")})",
        "١٢ شارع التحرير، الدقي، الجيزة",
        "555-444-333");

    static readonly (string Code, string Description, string Unit, decimal Price)[] Catalog =
    [
        ("AD-FP-COL", "إعلان ملون صفحة كاملة - الجريدة اليومية - عدد الجمعة", "صفحة", 185000m),
        ("AD-HP-BW", "إعلان أبيض وأسود نصف صفحة - المجلة الأسبوعية", "نصف صفحة", 42500m),
        ("WEB-BNR-728", "بانر إلكتروني 728×90 على الموقع (Leaderboard) لمدة أسبوع", "أسبوع", 12000m),
        ("PRN-OFFSET", "طباعة أوفست ٤ ألوان - كتيّب ٣٢ صفحة A4 - ورق كوشيه ١٥٠ جم", "نسخة", 18.75m),
        ("SUB-Y-PDF", "اشتراك سنوي في النسخة الرقمية PDF (عدد ٣٦٥)", "اشتراك", 1200m),
        ("CLS-LINE", "إعلان مبوّب - سطر واحد - قسم الوظائف \"مطلوب مهندس " + Ltr(".NET") + "\"", "سطر", 85m),
        ("SPN-ART", "مقال برعاية (Sponsored Article) مع تحسين SEO وروابط", "مقال", 25000m),
        ("PHOTO-LIC", "ترخيص استخدام صورة أرشيفية عالية الدقة © ١٩٥٢", "صورة", 3500m),
    ];

    public static Invoice Short() => Build("INV-2026-000123", 6, DigitStyle.ArabicIndic);

    /// <summary>Enough lines to run over several pages: repeated table header, page numbers, totals on the last page.</summary>
    public static Invoice Long() => Build("INV-2026-000124", 90, DigitStyle.Latin);

    static Invoice Build(string number, int lines, DigitStyle digits)
    {
        var items = Enumerable.Range(0, lines).Select(i =>
        {
            var c = Catalog[i % Catalog.Length];
            return new InvoiceLine($"{c.Code}-{i + 1:000}", c.Description, 1 + i % 4 * 5, c.Unit, c.Price, i % 3 == 0 ? 10 : 0);
        }).ToList();
        return new Invoice(number, new DateOnly(2026, 12, 8), new DateOnly(2027, 1, 7), Seller, Buyer, items, 14m, "ج.م",
            $"يُرجى السداد خلال ٣٠ يوماً بتحويل بنكي إلى الحساب رقم {Ltr("EG38 0019 0005 0000 0000 2631 8000 2")}. لا تُقبل المرتجعات بعد النشر.",
            digits);
    }
}
