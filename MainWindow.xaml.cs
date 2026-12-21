using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Media.Media3D;
using HelixToolkit.Geometry;
using HelixToolkit.SharpDX;
using HelixToolkit.Wpf.SharpDX;
using Microsoft.Win32;
using SolidDocRenderer.Models;
using SolidDocRenderer.Services;

namespace SolidDocRenderer;

public partial class MainWindow : Window
{
    private bool _isDimVisible;
    private bool _hasLoadedModel;
    private readonly PdfDrawingService _pdfService = new();
    private readonly ModelLoaderService _modelService = new();
    private readonly SolidWorksBridgeService _swBridge = new();
    private NatGeoCalloutManager _calloutManager = null!;
    private List<DimensionItem> _currentDimensions = new();

    public MainWindow()
    {
        InitializeComponent();

        View3D.EffectsManager = new DefaultEffectsManager();

        // Chi tiết mẫu hiển thị lúc mới mở app
        var builder = new MeshBuilder();
        builder.AddBox(new Vector3(0, 0, 0), 2.4f, 1.2f, 1.6f);
        builder.AddCylinder(new Vector3(-2.6f, 0, 0), new Vector3(2.6f, 0, 0), 0.32f, 36);
        builder.AddCylinder(new Vector3(-1.35f, 0, 0), new Vector3(-1.2f, 0, 0), 0.55f, 36);
        builder.AddCylinder(new Vector3(1.2f, 0, 0), new Vector3(1.35f, 0, 0), 0.55f, 36);
        builder.AddCylinder(new Vector3(0, 0.6f, 0), new Vector3(0, 1.2f, 0), 0.45f, 36);

        SampleModel.Geometry = builder.ToMeshGeometry3D();
        SampleModel.Material = PhongMaterials.PolishedSilver;

        _calloutManager = new NatGeoCalloutManager(CalloutOverlay, View3D);
        CompositionTarget.Rendering += (_, _) => _calloutManager.UpdatePositions();
    }

    private void TryAutoShowCallouts()
    {
        if (!_hasLoadedModel || _currentDimensions.Count == 0)
            return;

        if (SampleModel.Geometry is HelixToolkit.SharpDX.MeshGeometry3D mesh)
        {
            _calloutManager.BuildCallouts(_currentDimensions, mesh.Positions);
            _calloutManager.ShowAnimated();
        }
    }

    private void OnToggleDimClick(object sender, RoutedEventArgs e)
    {
        if (_currentDimensions.Count == 0)
        {
            var key = _isDimVisible ? "HideDimensionStory" : "ShowDimensionStory";
            if (FindResource(key) is Storyboard sb)
            {
                sb.Begin(this);
                _isDimVisible = !_isDimVisible;
            }
            return;
        }

        if (_calloutManager.IsActive)
            _calloutManager.HideAnimated();
        else
            _calloutManager.ShowAnimated();
    }

    private async void OnOpenModelClick(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Filter = "Mô hình 3D (*.stl;*.sldprt;*.sldasm)|*.stl;*.sldprt;*.sldasm|STL (*.stl)|*.stl|SolidWorks (*.sldprt;*.sldasm)|*.sldprt;*.sldasm"
        };

        if (dlg.ShowDialog() != true) return;

        string pathToLoad = dlg.FileName;
        string ext = System.IO.Path.GetExtension(pathToLoad).ToLowerInvariant();

        try
        {
            if (ext == ".sldprt" || ext == ".sldasm")
            {
                if (!_swBridge.IsSolidWorksInstalled())
                {
                    MessageBox.Show(
                        "Máy này không có SolidWorks nên chưa thể tự convert file .SLDPRT.\n\n" +
                        "• Trên laptop: hãy dùng file .STL.\n" +
                        "• Trên máy thùng có cài SolidWorks: bấm chọn thẳng .SLDPRT app sẽ tự convert ngầm!",
                        "Chưa có SolidWorks", MessageBoxButton.OK, MessageBoxImage.Information);
                    return;
                }

                var (stlPath, _) = await System.Threading.Tasks.Task.Run(() => _swBridge.ConvertWithMetadata(dlg.FileName));
                pathToLoad = stlPath;
            }

            var loaded = _modelService.LoadStl(pathToLoad);
            SampleModel.Geometry = loaded.Geometry;
            SampleModel.Material = PhongMaterials.PolishedSilver;
            _hasLoadedModel = true;

            // Ưu tiên nạp thông số gốc từ file .metadata.json đi kèm (nếu có)
            string sidecarJson = System.IO.Path.ChangeExtension(pathToLoad, ".metadata.json");
            if (System.IO.File.Exists(sidecarJson))
            {
                var json = System.IO.File.ReadAllText(sidecarJson);
                var meta = JsonSerializer.Deserialize<CadMetadataPackage>(json);
                if (meta != null && meta.Dimensions.Count > 0)
                {
                    _currentDimensions = meta.Dimensions.Select(d =>
                    {
                        bool hasPos = d.PosX != 0 || d.PosY != 0 || d.PosZ != 0;
                        Vector3? anchor = null;

                        if (hasPos)
                        {
                            // SolidWorks trả về mét -> đổi sang mm cho khớp với STL rồi chuẩn hóa theo cùng tâm/scale
                            var posMm = new Vector3(d.PosX * 1000f, d.PosY * 1000f, d.PosZ * 1000f);
                            anchor = (posMm - loaded.OriginalCenter) * loaded.ScaleFactor;
                        }

                        return new DimensionItem
                        {
                            Label = $"{d.FeatureName.ToUpperInvariant()} ({d.Category})",
                            Value = d.DisplayValue,
                            Unit = d.Unit,
                            NumericValue = d.RawValue,
                            Anchor3D = anchor
                        };
                    }).ToList();

                    SpecList.ItemsSource = _currentDimensions;
                    SpecPanel.Visibility = Visibility.Visible;
                }
            }

            OnResetCameraClick(sender, e);

            // Đã có cả model 3D và thông số (PDF hoặc metadata.json) thì tự động hiện thước đo NatGeo
            TryAutoShowCallouts();
        }
        catch (Exception ex)
        {
            MessageBox.Show($"Không nạp được model 3D:\n{ex.Message}", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
        }
    }

    private void OnOpenDrawingClick(object sender, RoutedEventArgs e)
    {
        var dlg = new OpenFileDialog
        {
            Filter = "Bản vẽ kỹ thuật (*.pdf;*.png;*.jpg;*.jpeg)|*.pdf;*.png;*.jpg;*.jpeg"
        };

        if (dlg.ShowDialog() != true) return;

        var ext = System.IO.Path.GetExtension(dlg.FileName).ToLowerInvariant();
        DrawingTitle.Text = System.IO.Path.GetFileName(dlg.FileName);

        if (ext == ".pdf")
        {
            var result = _pdfService.LoadPage(dlg.FileName, 0);
            DrawingImage.Source = result.Image;
            DrawingPanel.Visibility = Visibility.Visible;

            _currentDimensions = result.Dimensions;
            SpecList.ItemsSource = result.Dimensions;
            SpecPanel.Visibility = result.Dimensions.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

            if (result.Dimensions.Count == 0 && string.IsNullOrWhiteSpace(result.RawText))
            {
                MessageBox.Show("PDF này có thể là ảnh scan (không có text vector). Bước sau ta sẽ gắn OCR để đọc ảnh nhé!", "Thông báo");
                return;
            }

            // Đã có cả STL và PDF thì tự động hiện thước đo NatGeo ngay
            TryAutoShowCallouts();
        }
        else
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.UriSource = new Uri(dlg.FileName);
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.EndInit();

            DrawingImage.Source = bmp;
            DrawingPanel.Visibility = Visibility.Visible;
            SpecPanel.Visibility = Visibility.Collapsed;
            _currentDimensions.Clear();
            _calloutManager.Clear();
        }
    }

    private void OnSpecSelected(object sender, SelectionChangedEventArgs e)
    {
        if (SpecList.SelectedItem is not DimensionItem item) return;

        DimLabelText.Text = item.Label;
        DimValueText.Text = item.Value;
        DimUnitText.Text = string.IsNullOrEmpty(item.Unit) ? "" : $" {item.Unit}";

        if (FindResource("ShowDimensionStory") is Storyboard sb)
        {
            sb.Begin(this);
            _isDimVisible = true;
        }
    }

    private void OnResetCameraClick(object sender, RoutedEventArgs e)
    {
        View3D.Camera = new HelixToolkit.Wpf.SharpDX.PerspectiveCamera
        {
            Position = new Point3D(6, 5, 7),
            LookDirection = new Vector3D(-6, -5, -7),
            UpDirection = new Vector3D(0, 1, 0),
            FieldOfView = 45
        };
    }
}