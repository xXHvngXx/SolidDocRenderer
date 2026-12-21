using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using HelixToolkit.Wpf.SharpDX;
using SolidDocRenderer.Models;

namespace SolidDocRenderer.Services;

public class NatGeoCalloutManager
{
    private class CalloutVisual
    {
        public Vector3 Anchor3D { get; set; }
        public bool PlaceRight { get; set; }
        public int SlotIndex { get; set; }
        public int TotalInSide { get; set; }

        public Ellipse Dot { get; set; } = null!;
        public Ellipse PulseRing { get; set; } = null!;
        public Polyline LeaderLine { get; set; } = null!;
        public Border LabelCard { get; set; } = null!;
        public ScaleTransform DotScale { get; set; } = null!;
    }

    private readonly Canvas _canvas;
    private readonly Viewport3DX _viewport;
    private readonly List<CalloutVisual> _items = new();
    private bool _isActive;

    public bool IsActive => _isActive;

    public NatGeoCalloutManager(Canvas canvas, Viewport3DX viewport)
    {
        _canvas = canvas;
        _viewport = viewport;
    }

    public void BuildCallouts(IList<DimensionItem> dims, IList<Vector3>? meshPositions)
    {
        Clear();
        if (dims.Count == 0 || meshPositions == null || meshPositions.Count == 0)
            return;

        // Tối đa 8 thông số để khung hình thoáng và sắc nét như phim tài liệu
        var selected = dims.Take(8).ToList();
        var fallbackAnchors = PickWellDistributedAnchors(meshPositions, selected.Count);
        var accentBrush = new SolidColorBrush(Color.FromRgb(0xF5, 0xC5, 0x18)); // Vàng NatGeo
        var lineBrush = new SolidColorBrush(Color.FromArgb(230, 0xF5, 0xC5, 0x18));
        var cardBg = new SolidColorBrush(Color.FromArgb(220, 0x11, 0x14, 0x1A));

        // Đếm số thẻ mỗi bên (Trái / Phải) để chia slot theo chiều dọc không bao giờ đè nhau
        int rightTotal = (selected.Count + 1) / 2;
        int leftTotal = selected.Count / 2;
        int rightIdx = 0;
        int leftIdx = 0;

        for (int i = 0; i < selected.Count; i++)
        {
            var dim = selected[i];
            var anchor = dim.Anchor3D.HasValue
    ? SnapToNearestVertex(dim.Anchor3D.Value, meshPositions)
    : fallbackAnchors[i];
            bool placeRight = i % 2 == 0;
            int slot = placeRight ? rightIdx++ : leftIdx++;
            int totalInSide = placeRight ? rightTotal : leftTotal;

            // Vòng sáng lan tỏa tại điểm neo trên bề mặt 3D
            var pulseRing = new Ellipse
            {
                Width = 18,
                Height = 18,
                Stroke = accentBrush,
                StrokeThickness = 1.5,
                Opacity = 0
            };

            // Chấm neo chính bám sát bề mặt
            var dotScale = new ScaleTransform(0, 0, 4, 4);
            var dot = new Ellipse
            {
                Width = 8,
                Height = 8,
                Fill = accentBrush,
                Stroke = Brushes.White,
                StrokeThickness = 1.5,
                RenderTransform = dotScale
            };

            // Đường gióng gãy khúc (từ điểm neo trên vật thể -> ngang -> thẻ)
            var leader = new Polyline
            {
                Stroke = lineBrush,
                StrokeThickness = 1.5,
                StrokeLineJoin = PenLineJoin.Round,
                Opacity = 0
            };

            // Thẻ thông số kiểu NatGeo
            var stack = new StackPanel();
            stack.Children.Add(new TextBlock
            {
                Text = dim.Label,
                FontSize = 9.5,
                FontWeight = FontWeights.SemiBold,
                Foreground = accentBrush,
                FontFamily = new FontFamily("Segoe UI")
            });

            var valueRow = new StackPanel { Orientation = Orientation.Horizontal };
            valueRow.Children.Add(new TextBlock
            {
                Text = dim.DisplayTitle,
                FontSize = 20,
                FontWeight = FontWeights.Bold,
                Foreground = Brushes.White,
                FontFamily = new FontFamily("Consolas")
            });

            if (!string.IsNullOrEmpty(dim.Unit))
            {
                valueRow.Children.Add(new TextBlock
                {
                    Text = $" {dim.Unit}",
                    FontSize = 12,
                    Foreground = new SolidColorBrush(Color.FromRgb(0xB0, 0xB8, 0xC4)),
                    VerticalAlignment = VerticalAlignment.Bottom,
                    Margin = new Thickness(0, 0, 0, 2)
                });
            }
            stack.Children.Add(valueRow);

            var card = new Border
            {
                Child = stack,
                Background = cardBg,
                BorderBrush = accentBrush,
                BorderThickness = placeRight ? new Thickness(2.5, 0, 0, 0) : new Thickness(0, 0, 2.5, 0),
                Padding = new Thickness(10, 5, 10, 5),
                CornerRadius = new CornerRadius(2),
                Opacity = 0
            };

            _canvas.Children.Add(pulseRing);
            _canvas.Children.Add(leader);
            _canvas.Children.Add(dot);
            _canvas.Children.Add(card);

            _items.Add(new CalloutVisual
            {
                Anchor3D = anchor,
                PlaceRight = placeRight,
                SlotIndex = slot,
                TotalInSide = totalInSide,
                Dot = dot,
                PulseRing = pulseRing,
                LeaderLine = leader,
                LabelCard = card,
                DotScale = dotScale
            });
        }

        // Cập nhật vị trí ngay lập tức để không bị nháy ở góc (0,0)
        UpdatePositions();
    }

    public void ShowAnimated()
    {
        if (_items.Count == 0) return;
        _isActive = true;
        UpdatePositions();

        var easeOut = new CubicEase { EasingMode = EasingMode.EaseOut };

        for (int i = 0; i < _items.Count; i++)
        {
            var item = _items[i];
            var delay = TimeSpan.FromMilliseconds(i * 180);

            var popX = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(300))
            {
                BeginTime = delay,
                EasingFunction = new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.45 }
            };
            var popY = popX.Clone();
            item.DotScale.BeginAnimation(ScaleTransform.ScaleXProperty, popX);
            item.DotScale.BeginAnimation(ScaleTransform.ScaleYProperty, popY);

            var fadeLine = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(380))
            {
                BeginTime = delay + TimeSpan.FromMilliseconds(110),
                EasingFunction = easeOut
            };
            item.LeaderLine.BeginAnimation(UIElement.OpacityProperty, fadeLine);

            var fadeCard = new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(440))
            {
                BeginTime = delay + TimeSpan.FromMilliseconds(220),
                EasingFunction = easeOut
            };
            item.LabelCard.BeginAnimation(UIElement.OpacityProperty, fadeCard);

            var pulseOpacity = new DoubleAnimation(0.85, 0.0, TimeSpan.FromSeconds(1.6))
            {
                BeginTime = delay,
                RepeatBehavior = RepeatBehavior.Forever
            };
            item.PulseRing.BeginAnimation(UIElement.OpacityProperty, pulseOpacity);
        }
    }

    public void HideAnimated()
    {
        _isActive = false;
        var dur = TimeSpan.FromMilliseconds(250);

        foreach (var item in _items)
        {
            item.DotScale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0, dur));
            item.DotScale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0, dur));
            item.LeaderLine.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, dur));
            item.LabelCard.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, dur));
            item.PulseRing.BeginAnimation(UIElement.OpacityProperty, new DoubleAnimation(0, dur));
        }
    }

    public void UpdatePositions()
    {
        if (_items.Count == 0) return;

        double vpW = _viewport.ActualWidth;
        double vpH = _viewport.ActualHeight;
        if (vpW <= 0 || vpH <= 0) return;

        // Sắp xếp lại các thẻ trên mỗi bên để chia hàng dọc gọn gàng, tránh đè lên nhau
        foreach (var item in _items)
        {
            if (Project3DTo2D(item.Anchor3D, vpW, vpH) is not Point screenPt) continue;

            // 1. Chấm neo & vòng pulse bám chặt 100% đúng tọa độ đỉnh trên mesh 3D
            Canvas.SetLeft(item.Dot, screenPt.X - 4);
            Canvas.SetTop(item.Dot, screenPt.Y - 4);
            Canvas.SetLeft(item.PulseRing, screenPt.X - 9);
            Canvas.SetTop(item.PulseRing, screenPt.Y - 9);

            // 2. Đo kích thước thẻ thông số
            item.LabelCard.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double cardW = item.LabelCard.DesiredSize.Width;
            double cardH = item.LabelCard.DesiredSize.Height;

            // 3. Tọa độ Y của hàng thẻ: căn giữa theo chiều cao vùng 3D, cách đều nhau 88px
            double spacingY = Math.Max(cardH + 28, 86);
            double totalHeight = (item.TotalInSide - 1) * spacingY;
            double targetY = (vpH * 0.5) - (totalHeight * 0.5) + (item.SlotIndex * spacingY);
            targetY = Math.Clamp(targetY, 70, Math.Max(70, vpH - 70));

            // 4. Tọa độ X của cột thẻ (đảm bảo min <= max để Math.Clamp không bao giờ lỗi)
            double rightMin = Math.Max(vpW * 0.52, screenPt.X + 60);
            double rightMax = vpW - cardW - 360;

            double rightColumnX;
            if (rightMax >= rightMin)
            {
                rightColumnX = Math.Clamp(vpW * 0.62, rightMin, rightMax);
            }
            else
            {
                rightColumnX = Math.Max(20, vpW - cardW - 24);
            }

            double leftMax = Math.Max(36, Math.Min(vpW * 0.14, screenPt.X - cardW - 60));
            double leftColumnX = Math.Clamp(vpW * 0.10, 36, leftMax);

            var p0 = new Point(screenPt.X, screenPt.Y);
            Point p1, p2;
            double cardLeft;

            if (item.PlaceRight)
            {
                double elbowX = Math.Max(screenPt.X + 32, rightColumnX - 28);
                p1 = new Point(elbowX, targetY);
                p2 = new Point(rightColumnX + cardW, targetY);
                cardLeft = rightColumnX;
            }
            else
            {
                double elbowX = Math.Min(screenPt.X - 32, leftColumnX + cardW + 28);
                p1 = new Point(elbowX, targetY);
                p2 = new Point(leftColumnX, targetY);
                cardLeft = leftColumnX;
            }

            item.LeaderLine.Points = new PointCollection { p0, p1, p2 };
            Canvas.SetLeft(item.LabelCard, cardLeft);
            Canvas.SetTop(item.LabelCard, targetY - cardH - 4);
        }
    }

    private Point? Project3DTo2D(Vector3 point, double w, double h)
    {
        if (_viewport.Camera is not PerspectiveCamera cam)
            return null;

        var pos = new Vector3((float)cam.Position.X, (float)cam.Position.Y, (float)cam.Position.Z);
        var look = Vector3.Normalize(new Vector3((float)cam.LookDirection.X, (float)cam.LookDirection.Y, (float)cam.LookDirection.Z));
        var up = Vector3.Normalize(new Vector3((float)cam.UpDirection.X, (float)cam.UpDirection.Y, (float)cam.UpDirection.Z));
        var right = Vector3.Normalize(Vector3.Cross(look, up));
        var trueUp = Vector3.Cross(right, look);

        var toPoint = point - pos;
        float z = Vector3.Dot(toPoint, look);
        if (z <= 0.01f) return null; // Điểm nằm sau camera

        float x = Vector3.Dot(toPoint, right);
        float y = Vector3.Dot(toPoint, trueUp);

        // HelixToolkit.Wpf.SharpDX dùng Vertical FieldOfView
        double fovRad = cam.FieldOfView * Math.PI / 180.0;
        double halfH = Math.Tan(fovRad * 0.5);
        double halfW = halfH * (w / h);

        double ndcX = (x / z) / halfW;
        double ndcY = (y / z) / halfH;

        return new Point((ndcX * 0.5 + 0.5) * w, (0.5 - ndcY * 0.5) * h);
    }

    public void Clear()
    {
        _canvas.Children.Clear();
        _items.Clear();
        _isActive = false;
    }

    private static List<Vector3> PickWellDistributedAnchors(IList<Vector3> positions, int count)
    {
        // Lấy mẫu thưa từ lưới tam giác thật để xử lý nhanh cả file STL nặng
        int step = Math.Max(1, positions.Count / 800);
        var sampled = new List<Vector3>();
        for (int i = 0; i < positions.Count; i += step)
            sampled.Add(positions[i]);

        // Chia góc quanh trục Y để mỗi điểm neo nằm ở một vùng bề mặt khác nhau của vật thể
        var ordered = sampled
            .OrderBy(p => MathF.Atan2(p.Z, p.X))
            .ThenByDescending(p => p.LengthSquared())
            .ToList();

        var result = new List<Vector3>();
        int bucketSize = Math.Max(1, ordered.Count / count);
        for (int i = 0; i < count; i++)
        {
            int idx = Math.Min(ordered.Count - 1, i * bucketSize + bucketSize / 2);
            result.Add(ordered[idx]);
        }
        return result;
    }

    private static Vector3 SnapToNearestVertex(Vector3 target, IList<Vector3> positions)
    {
        int step = Math.Max(1, positions.Count / 1500);
        var best = target;
        float bestDistSq = float.MaxValue;

        for (int i = 0; i < positions.Count; i += step)
        {
            float distSq = Vector3.DistanceSquared(target, positions[i]);
            if (distSq < bestDistSq)
            {
                bestDistSq = distSq;
                best = positions[i];
            }
        }

        return best;
    }
}