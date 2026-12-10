using System.Drawing;
using System.Drawing.Printing;
using System.Globalization;
using KolayPOS.Data;

namespace KolayPOS.Server;

public sealed record PrintExecutionResult(bool Printed, string Message, string? OutputFilePath = null);

/// <summary>
/// Prints 58mm/80mm customer receipts and kitchen batch tickets directly to a Windows printer
/// without showing print dialogs. Virtual PDF/XPS printers automatically write to Veri\Fisler\.
/// </summary>
public sealed class ReceiptPrinter
{
    private static readonly CultureInfo TrCulture = CultureInfo.GetCultureInfo("tr-TR");
    private readonly string _receiptsDir;
    private readonly Action<string>? _log;
    private readonly object _printLock = new();

    public ReceiptPrinter(string receiptsDir, Action<string>? onLog = null)
    {
        _receiptsDir = receiptsDir;
        _log = onLog;
    }

    public static (string? DefaultPrinter, List<string> Printers) GetInstalledPrinters()
    {
        var list = new List<string>();
        string? defPrinter = null;
        try
        {
            foreach (string name in PrinterSettings.InstalledPrinters)
                list.Add(name);

            list.Sort(StringComparer.CurrentCultureIgnoreCase);
            using var doc = new PrintDocument();
            defPrinter = doc.PrinterSettings.PrinterName;
        }
        catch { }
        return (defPrinter, list);
    }

    public PrintExecutionResult PrintCustomerReceipt(OrderDto order, Dictionary<string, string> settings)
    {
        var printerName = settings.GetValueOrDefault("printer_name", "");
        var paperWidth = settings.GetValueOrDefault("printer_paper_width", "80mm");
        var businessName = settings.GetValueOrDefault("business_name", "KolayPOS");
        if (string.IsNullOrWhiteSpace(businessName)) businessName = "KolayPOS";

        var lines = BuildCustomerReceiptLines(order, businessName);
        return PrintLines(lines, printerName, paperWidth, $"fis_{order.Id}_{DateTime.Now:yyyyMMdd_HHmmss}");
    }

    public PrintExecutionResult PrintKitchenTicket(OrderDto order, int batchNo, Dictionary<string, string> settings)
    {
        var batchItems = order.Items.Where(i => i.BatchNo == batchNo).ToList();
        if (batchItems.Count == 0)
            batchItems = order.Items.Where(i => i.KitchenStatus != "ready").ToList();
        if (batchItems.Count == 0)
            return new PrintExecutionResult(false, "Yazdirilacak mutfak kalemi yok.");

        var kitchenPrinter = settings.GetValueOrDefault("kitchen_printer_name", "");
        if (string.IsNullOrWhiteSpace(kitchenPrinter))
            kitchenPrinter = settings.GetValueOrDefault("printer_name", "");
        var paperWidth = settings.GetValueOrDefault("printer_paper_width", "80mm");

        var lines = BuildKitchenTicketLines(order, batchNo, batchItems);
        return PrintLines(lines, kitchenPrinter, paperWidth, $"mutfak_{order.Id}_b{batchNo}_{DateTime.Now:yyyyMMdd_HHmmss}");
    }

    public PrintExecutionResult PrintTestReceipt(Dictionary<string, string> settings)
    {
        var printerName = settings.GetValueOrDefault("printer_name", "");
        var paperWidth = settings.GetValueOrDefault("printer_paper_width", "80mm");
        var businessName = settings.GetValueOrDefault("business_name", "KolayPOS");
        if (string.IsNullOrWhiteSpace(businessName)) businessName = "KolayPOS";

        var lines = new List<ReceiptLine>
        {
            ReceiptLine.CenterBold(businessName, 11.5f),
            ReceiptLine.Center("YAZICI TEST FİŞİ", 9.5f),
            ReceiptLine.Center(DateTime.Now.ToString("dd.MM.yyyy HH:mm"), 8.5f),
            ReceiptLine.Separator(),
            ReceiptLine.Row("1x Adana Kebap", FormatMoney(340m), bold: false),
            ReceiptLine.Note("Not: Acısız"),
            ReceiptLine.Row("2x Çay", FormatMoney(50m), bold: false),
            ReceiptLine.Separator(),
            ReceiptLine.Row("TOPLAM", FormatMoney(390m), bold: true, size: 10.5f),
            ReceiptLine.Separator(),
            ReceiptLine.Center("Otomatik yazdırma aktif!", 8.5f)
        };

        return PrintLines(lines, printerName, paperWidth, $"test_{DateTime.Now:yyyyMMdd_HHmmss}");
    }

    private static List<ReceiptLine> BuildCustomerReceiptLines(OrderDto order, string businessName)
    {
        var created = DateTime.TryParse(order.ClosedAt ?? order.UpdatedAt ?? order.CreatedAt, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var dt)
            ? dt
            : DateTime.Now;

        var lines = new List<ReceiptLine>
        {
            ReceiptLine.CenterBold(businessName, 11.5f),
            ReceiptLine.Center($"{order.TableName}  •  Fiş #{order.Id}", 9f),
            ReceiptLine.Center(created.ToString("dd.MM.yyyy HH:mm"), 8.5f),
            ReceiptLine.Separator()
        };

        foreach (var item in order.Items.OrderBy(i => i.BatchNo).ThenBy(i => i.Id))
        {
            var qtyText = item.Quantity == Math.Truncate(item.Quantity)
                ? ((int)item.Quantity).ToString(TrCulture)
                : item.Quantity.ToString("0.##", TrCulture);
            lines.Add(ReceiptLine.Row($"{qtyText}x {item.Name}", FormatMoney(item.UnitPrice * item.Quantity), bold: false));
            if (!string.IsNullOrWhiteSpace(item.Note))
                lines.Add(ReceiptLine.Note($"Not: {item.Note}"));
        }

        lines.Add(ReceiptLine.Separator());
        lines.Add(ReceiptLine.Row("Ara Toplam", FormatMoney(order.Subtotal), bold: false));
        if (order.DiscountAmount > 0)
            lines.Add(ReceiptLine.Row("Self Servis İnd.", "-" + FormatMoney(order.DiscountAmount), bold: false));

        var taxLabel = order.TaxType == "fixed"
            ? $"Vergi ({(order.TaxIncluded ? "Dahil" : "Hariç")})"
            : $"KDV (%{order.TaxRate:0.##} {(order.TaxIncluded ? "Dahil" : "Hariç")})";
        lines.Add(ReceiptLine.Row(taxLabel, FormatMoney(order.TaxAmount), bold: false));
        lines.Add(ReceiptLine.Separator());
        lines.Add(ReceiptLine.Row("TOPLAM", FormatMoney(order.GrandTotal), bold: true, size: 11f));

        if (!string.IsNullOrWhiteSpace(order.PaymentMethod))
            lines.Add(ReceiptLine.Row("Ödeme", order.PaymentMethod, bold: true, size: 9f));

        lines.Add(ReceiptLine.Separator());
        lines.Add(ReceiptLine.Center("Afiyet Olsun!", 9f));
        return lines;
    }

    private static List<ReceiptLine> BuildKitchenTicketLines(OrderDto order, int batchNo, List<OrderItemDto> items)
    {
        var title = batchNo > 1 ? $"EK SİPARİŞ (PARTİ #{batchNo})" : "MUTFAK SİPARİŞ FİŞİ";
        var lines = new List<ReceiptLine>
        {
            ReceiptLine.CenterBold(title, 10.5f),
            ReceiptLine.CenterBold(order.TableName, 12f),
            ReceiptLine.Center($"Sipariş #{order.Id}  •  {DateTime.Now:HH:mm:ss}", 8.5f),
            ReceiptLine.Separator()
        };

        foreach (var item in items.OrderBy(i => i.Station).ThenBy(i => i.Id))
        {
            var qtyText = item.Quantity == Math.Truncate(item.Quantity)
                ? ((int)item.Quantity).ToString(TrCulture)
                : item.Quantity.ToString("0.##", TrCulture);
            lines.Add(ReceiptLine.LeftBold($"{qtyText}x {item.Name}", 10.5f));
            lines.Add(ReceiptLine.Note($"[{item.Station}]"));
            if (!string.IsNullOrWhiteSpace(item.Note))
                lines.Add(ReceiptLine.LeftBold($"  >> NOT: {item.Note}", 9.5f));
        }

        lines.Add(ReceiptLine.Separator());
        return lines;
    }

    private PrintExecutionResult PrintLines(List<ReceiptLine> lines, string requestedPrinter, string paperWidth, string filePrefix)
    {
        lock (_printLock)
        {
            try
            {
                using var doc = new PrintDocument();
                doc.PrintController = new StandardPrintController();

                if (!string.IsNullOrWhiteSpace(requestedPrinter))
                    doc.PrinterSettings.PrinterName = requestedPrinter.Trim();

                var activePrinter = doc.PrinterSettings.PrinterName;
                if (string.IsNullOrWhiteSpace(activePrinter) || !doc.PrinterSettings.IsValid)
                {
                    var msg = string.IsNullOrWhiteSpace(requestedPrinter)
                        ? "Geçerli bir Windows yazıcısı bulunamadı."
                        : $"Yazıcı bulunamadı: '{requestedPrinter}'.";
                    _log?.Invoke($"Yazdırma atlandı: {msg}");
                    return new PrintExecutionResult(false, msg);
                }

                bool is58 = string.Equals(paperWidth, "58mm", StringComparison.OrdinalIgnoreCase);
                int pageWidth = is58 ? 220 : 305; // hundredths of an inch (~56mm / ~77.5mm)
                int margin = 6;
                float printableWidth = pageWidth - margin * 2;

                int totalHeight = MeasureTotalHeight(lines, printableWidth) + 28;
                totalHeight = Math.Max(totalHeight, 160);

                doc.DefaultPageSettings.Margins = new Margins(margin, margin, margin, margin);
                doc.DefaultPageSettings.PaperSize = new PaperSize("KolayPOSReceipt", pageWidth, totalHeight);

                string? outputPath = null;
                if (IsVirtualFilePrinter(activePrinter))
                {
                    Directory.CreateDirectory(_receiptsDir);
                    var ext = activePrinter.Contains("XPS", StringComparison.OrdinalIgnoreCase) ? "oxps" : "pdf";
                    outputPath = Path.Combine(_receiptsDir, $"{filePrefix}.{ext}");
                    doc.PrinterSettings.PrintToFile = true;
                    doc.PrinterSettings.PrintFileName = outputPath;
                }

                doc.PrintPage += (_, e) =>
                {
                    if (e.Graphics == null) return;
                    DrawReceipt(e.Graphics, lines, e.MarginBounds);
                    e.HasMorePages = false;
                };

                doc.Print();

                var okMsg = outputPath != null
                    ? $"Fiş PDF olarak kaydedildi ({activePrinter}): {Path.GetFileName(outputPath)}"
                    : $"Fiş yazdırıldı ({activePrinter}).";
                _log?.Invoke(okMsg);
                return new PrintExecutionResult(true, okMsg, outputPath);
            }
            catch (Exception ex)
            {
                var errMsg = $"Yazdırma hatası: {ex.Message}";
                _log?.Invoke(errMsg);
                return new PrintExecutionResult(false, errMsg);
            }
        }
    }

    private static bool IsVirtualFilePrinter(string printerName)
    {
        return printerName.Contains("Print to PDF", StringComparison.OrdinalIgnoreCase)
            || printerName.Contains("XPS Document Writer", StringComparison.OrdinalIgnoreCase);
    }

    private static int MeasureTotalHeight(List<ReceiptLine> lines, float printableWidth)
    {
        using var bmp = new Bitmap(1, 1);
        using var g = Graphics.FromImage(bmp);
        float y = 4f;

        foreach (var line in lines)
        {
            if (line.Kind == ReceiptLineKind.Separator)
            {
                y += 10f;
                continue;
            }

            using var font = CreateFont(line);
            float textWidth = line.Kind == ReceiptLineKind.Row
                ? Math.Max(60f, printableWidth * 0.62f)
                : printableWidth;
            var measured = g.MeasureString(line.LeftText, font, (int)Math.Ceiling(textWidth));
            y += Math.Max(font.GetHeight(g), measured.Height) + 2f;
        }
        return (int)Math.Ceiling(y);
    }

    private static void DrawReceipt(Graphics g, List<ReceiptLine> lines, Rectangle bounds)
    {
        float y = bounds.Top;
        float width = bounds.Width;
        using var dashPen = new Pen(Color.Black, 1f) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };

        foreach (var line in lines)
        {
            if (line.Kind == ReceiptLineKind.Separator)
            {
                y += 4f;
                g.DrawLine(dashPen, bounds.Left, y, bounds.Right, y);
                y += 6f;
                continue;
            }

            using var font = CreateFont(line);
            if (line.Kind == ReceiptLineKind.Center)
            {
                using var sf = new StringFormat { Alignment = StringAlignment.Center };
                var sz = g.MeasureString(line.LeftText, font, (int)Math.Ceiling(width), sf);
                g.DrawString(line.LeftText, font, Brushes.Black, new RectangleF(bounds.Left, y, width, sz.Height + 2f), sf);
                y += sz.Height + 2f;
            }
            else if (line.Kind == ReceiptLineKind.Row)
            {
                float rightColWidth = Math.Min(95f, width * 0.38f);
                float leftColWidth = Math.Max(50f, width - rightColWidth - 4f);
                using var sfLeft = new StringFormat { Alignment = StringAlignment.Near };
                using var sfRight = new StringFormat { Alignment = StringAlignment.Far };

                var szLeft = g.MeasureString(line.LeftText, font, (int)Math.Ceiling(leftColWidth), sfLeft);
                var rowH = Math.Max(font.GetHeight(g), szLeft.Height);
                g.DrawString(line.LeftText, font, Brushes.Black, new RectangleF(bounds.Left, y, leftColWidth, rowH + 2f), sfLeft);
                g.DrawString(line.RightText, font, Brushes.Black, new RectangleF(bounds.Right - rightColWidth, y, rightColWidth, rowH + 2f), sfRight);
                y += rowH + 2f;
            }
            else
            {
                var sz = g.MeasureString(line.LeftText, font, (int)Math.Ceiling(width));
                g.DrawString(line.LeftText, font, Brushes.Black, new RectangleF(bounds.Left, y, width, sz.Height + 2f));
                y += sz.Height + 2f;
            }
        }
    }

    private static Font CreateFont(ReceiptLine line)
    {
        var style = line.Bold ? FontStyle.Bold : FontStyle.Regular;
        return new Font("Segoe UI", line.FontSize, style);
    }

    private static string FormatMoney(decimal amount) =>
        amount.ToString("N2", TrCulture) + " ₺";

    private enum ReceiptLineKind { Center, Left, Row, Separator }

    private sealed record ReceiptLine(ReceiptLineKind Kind, string LeftText, string RightText, bool Bold, float FontSize)
    {
        public static ReceiptLine Center(string text, float size = 9f) => new(ReceiptLineKind.Center, text, "", false, size);
        public static ReceiptLine CenterBold(string text, float size = 10f) => new(ReceiptLineKind.Center, text, "", true, size);
        public static ReceiptLine LeftBold(string text, float size = 9.5f) => new(ReceiptLineKind.Left, text, "", true, size);
        public static ReceiptLine Note(string text) => new(ReceiptLineKind.Left, text, "", false, 8f);
        public static ReceiptLine Row(string left, string right, bool bold = false, float size = 8.5f) => new(ReceiptLineKind.Row, left, right, bold, size);
        public static ReceiptLine Separator() => new(ReceiptLineKind.Separator, "", "", false, 8f);
    }
}
