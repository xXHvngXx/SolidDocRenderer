using System.Windows;
using System.Numerics;
namespace SolidDocRenderer.Models;

public enum DimensionCategory
{
    Diameter,   // Ø - Lỗ / Trụ
    Radius,     // R - Bán kính bo
    Thread,     // M - Ren
    Chamfer,    // C - Vát mép
    Angle,      // ° - Góc nghiêng
    Tolerance,  // ± - Dung sai
    Linear,     // Kích thước dài / rộng / cao
    Other
}

public class DimensionItem
{
    public DimensionCategory Category { get; set; } = DimensionCategory.Other;
    public string Label { get; set; } = "KÍCH THƯỚC";
    public string Value { get; set; } = "";
    public string RawText { get; set; } = "";
    public string Unit { get; set; } = "mm";
    public int Quantity { get; set; } = 1;
    public double? NumericValue { get; set; }
    public string? Tolerance { get; set; }
    public string? Note { get; set; }        // VD: THRU, SÂU 10, x45°
    public int PageIndex { get; set; } = 0;

    public Vector3? Anchor3D { get; set; }

    // Tọa độ chuẩn hóa (0..1) trên trang PDF để tô sáng đúng vị trí bản vẽ 2D
    public Rect NormalizedBounds { get; set; } = Rect.Empty;

    public string DisplayTitle => Quantity > 1 ? $"{Quantity}x {Value}" : Value;

    public override string ToString()
    {
        var qty = Quantity > 1 ? $"{Quantity}x " : "";
        var tol = !string.IsNullOrEmpty(Tolerance) ? $" {Tolerance}" : "";
        var note = !string.IsNullOrEmpty(Note) ? $" ({Note})" : "";
        var unit = string.IsNullOrEmpty(Unit) ? "" : $" {Unit}";
        return $"{Label}: {qty}{Value}{tol}{unit}{note}";
    }
}