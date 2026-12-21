using Docnet.Core;
using Docnet.Core.Models;
using Docnet.Core.Readers;
using SolidDocRenderer.Models;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace SolidDocRenderer.Services;

public class PdfAnalysisResult
{
    public int PageCount { get; set; }
    public int PageIndex { get; set; }
    public BitmapSource Image { get; set; } = null!;
    public List<DimensionItem> Dimensions { get; set; } = new();
    public string RawText { get; set; } = string.Empty;
}

public class PdfDrawingService
{
    private record TextToken(string Text, Rect NormBounds);

    public PdfAnalysisResult LoadPage(string pdfPath, int pageIndex = 0)
    {
        using var docReader = DocLib.Instance.GetDocReader(pdfPath, new PageDimensions(1200, 1600));
        int pageCount = docReader.GetPageCount();
        pageIndex = Math.Clamp(pageIndex, 0, Math.Max(0, pageCount - 1));

        using var pageReader = docReader.GetPageReader(pageIndex);

        // 1. Render ảnh PDF sắc nét
        var rawBytes = pageReader.GetImage();
        int width = pageReader.GetPageWidth();
        int height = pageReader.GetPageHeight();

        var bitmap = BitmapSource.Create(
            width, height, 96, 96,
            PixelFormats.Bgra32, null,
            rawBytes, width * 4);
        bitmap.Freeze();

        // 2. Lấy ký tự kèm tọa độ để gom thành từng dòng / cụm văn bản
        var tokens = ExtractTextTokens(pageReader, width, height);
        var rawText = pageReader.GetText() ?? string.Empty;

        // 3. Phân tích kích thước kỹ thuật động
        var dimensions = ParseDimensionsFromTokens(tokens, pageIndex);

        return new PdfAnalysisResult
        {
            PageCount = pageCount,
            PageIndex = pageIndex,
            Image = bitmap,
            Dimensions = dimensions,
            RawText = rawText
        };
    }

    private List<TextToken> ExtractTextTokens(IPageReader pageReader, int pageW, int pageH)
    {
        var chars = pageReader.GetCharacters()?.ToList();
        if (chars == null || chars.Count == 0 || pageW <= 0 || pageH <= 0)
            return new List<TextToken>();

        // Gom các ký tự gần nhau trên cùng một hàng thành từng cụm (token)
        var sorted = chars
            .Where(c => c.Char != '\r' && c.Char != '\n' && c.Char != '\0')
            .OrderBy(c => Math.Round(c.Box.Top / 6.0))
            .ThenBy(c => c.Box.Left)
            .ToList();

        var tokens = new List<TextToken>();
        var sb = new StringBuilder();
        double minX = 0, minY = 0, maxX = 0, maxY = 0;
        double lastRight = -999, lastTop = -999, avgCharW = 8;

        void Flush()
        {
            var t = sb.ToString().Trim();
            if (!string.IsNullOrEmpty(t))
            {
                var norm = new Rect(
                    Math.Clamp(minX / pageW, 0, 1),
                    Math.Clamp(minY / pageH, 0, 1),
                    Math.Clamp((maxX - minX) / pageW, 0, 1),
                    Math.Clamp((maxY - minY) / pageH, 0, 1));
                tokens.Add(new TextToken(t, norm));
            }
            sb.Clear();
        }

        foreach (var ch in sorted)
        {
            double boxW = Math.Max(1, ch.Box.Right - ch.Box.Left);
            double gapX = ch.Box.Left - lastRight;
            double gapY = Math.Abs(ch.Box.Top - lastTop);

            bool isNewCluster = sb.Length > 0 && (gapY > 8 || gapX > avgCharW * 2.2);
            if (isNewCluster)
            {
                Flush();
            }

            if (sb.Length == 0)
            {
                minX = ch.Box.Left;
                minY = ch.Box.Top;
                maxX = ch.Box.Right;
                maxY = ch.Box.Bottom;
                avgCharW = boxW;
            }
            else
            {
                if (gapX > avgCharW * 0.45 && sb[^1] != ' ' && ch.Char != ' ')
                    sb.Append(' ');

                minX = Math.Min(minX, ch.Box.Left);
                minY = Math.Min(minY, ch.Box.Top);
                maxX = Math.Max(maxX, ch.Box.Right);
                maxY = Math.Max(maxY, ch.Box.Bottom);
                avgCharW = (avgCharW + boxW) * 0.5;
            }

            sb.Append(ch.Char);
            lastRight = ch.Box.Right;
            lastTop = ch.Box.Top;
        }
        Flush();

        return tokens;
    }

    private List<DimensionItem> ParseDimensionsFromTokens(List<TextToken> tokens, int pageIndex)
    {
        var results = new List<DimensionItem>();

        // Bắt: [SLx] [Ký hiệu Ø/R/M/C/±] [Giá trị] [Dung sai tùy chọn] [Ghi chú THRU/DP/↓]
        var regex = new Regex(
            @"(?:(?<qty>\d+)\s*[xX×]\s*)?" +
            @"(?<sym>[Øø∅ΦRMC]|±)\s*" +
            @"(?<val>\d+(?:[.,]\d+)?(?:\s*[xX×]\s*\d+(?:[.,]\d+)?)?)" +
            @"(?:\s*(?<tol>±\s*\d+(?:[.,]\d+)?))?" +
            @"(?:\s*(?<note>THRU|DEEP|DP|↓|SÂU(?:\s*\d+(?:[.,]\d+)?)?))?",
            RegexOptions.IgnoreCase);

        var angleRegex = new Regex(@"(?<val>\d+(?:[.,]\d+)?)\s*°");
        var tolOnlyRegex = new Regex(@"(?<val>\d+(?:[.,]\d+)?)\s*(?<tol>±\s*\d+(?:[.,]\d+)?)");

        foreach (var token in tokens)
        {
            // Bỏ qua vùng khung tên thường nằm sát góc dưới bên phải
            bool isTitleBlock = token.NormBounds.Left > 0.72 && token.NormBounds.Top > 0.80;
            if (isTitleBlock) continue;

            // Bỏ qua chuỗi ngày tháng (VD: 12-2026) hoặc tỉ lệ (1:2)
            if (Regex.IsMatch(token.Text, @"^\d{1,2}[-/]\d{4}$") ||
                Regex.IsMatch(token.Text, @"^\d+\s*:\s*\d+$"))
                continue;

            bool matched = false;

            foreach (Match m in regex.Matches(token.Text))
            {
                matched = true;
                var sym = m.Groups["sym"].Value.ToUpperInvariant();
                var valRaw = m.Groups["val"].Value.Replace(',', '.').Replace(" ", "");
                var qty = m.Groups["qty"].Success ? int.Parse(m.Groups["qty"].Value) : 1;
                var tol = m.Groups["tol"].Success ? m.Groups["tol"].Value.Replace(" ", "") : null;
                var note = m.Groups["note"].Success ? m.Groups["note"].Value.Trim() : null;

                double? num = double.TryParse(valRaw.Split('x', 'X', '×')[0], NumberStyles.Any, CultureInfo.InvariantCulture, out var parsed)
                    ? parsed : null;

                var (cat, label, unit) = sym switch
                {
                    "Ø" or "∅" or "Φ" => (DimensionCategory.Diameter, "ĐƯỜNG KÍNH LỖ / TRỤ", "mm"),
                    "R" => (DimensionCategory.Radius, "BÁN KÍNH BO (FILLET)", "mm"),
                    "M" => (DimensionCategory.Thread, "REN TIÊU CHUẨN", ""),
                    "C" => (DimensionCategory.Chamfer, "VÁT MÉP (CHAMFER)", "mm"),
                    "±" => (DimensionCategory.Tolerance, "DUNG SAI", "mm"),
                    _ => (DimensionCategory.Other, "KÍCH THƯỚC", "mm")
                };

                results.Add(new DimensionItem
                {
                    Category = cat,
                    Label = label,
                    Value = $"{sym}{valRaw}",
                    RawText = m.Value.Trim(),
                    Unit = unit,
                    Quantity = qty,
                    NumericValue = num,
                    Tolerance = tol,
                    Note = note,
                    PageIndex = pageIndex,
                    NormalizedBounds = token.NormBounds
                });
            }

            if (matched) continue;

            // Bắt góc nghiêng (VD: 45°)
            foreach (Match m in angleRegex.Matches(token.Text))
            {
                var val = m.Groups["val"].Value.Replace(',', '.');
                results.Add(new DimensionItem
                {
                    Category = DimensionCategory.Angle,
                    Label = "GÓC NGHIÊNG",
                    Value = $"{val}°",
                    RawText = m.Value.Trim(),
                    Unit = "",
                    PageIndex = pageIndex,
                    NormalizedBounds = token.NormBounds
                });
                matched = true;
            }

            if (matched) continue;

            // Bắt kích thước dài kèm dung sai (VD: 120.5 ±0.05)
            foreach (Match m in tolOnlyRegex.Matches(token.Text))
            {
                var val = m.Groups["val"].Value.Replace(',', '.');
                var tol = m.Groups["tol"].Value.Replace(" ", "");
                results.Add(new DimensionItem
                {
                    Category = DimensionCategory.Linear,
                    Label = "KÍCH THƯỚC & DUNG SAI",
                    Value = val,
                    Tolerance = tol,
                    RawText = m.Value.Trim(),
                    Unit = "mm",
                    PageIndex = pageIndex,
                    NormalizedBounds = token.NormBounds
                });
            }
        }

        // Lọc trùng giữ bản ghi đầu tiên và sắp xếp theo nhóm kỹ thuật
        return results
            .GroupBy(d => $"{d.Category}|{d.Quantity}|{d.Value}|{d.Tolerance}")
            .Select(g => g.First())
            .OrderBy(d => d.Category)
            .ThenBy(d => d.Value)
            .ToList();
    }
}