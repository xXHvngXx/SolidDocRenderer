using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using SolidDocRenderer.Models;

namespace SolidDocRenderer.Services;

public class SolidWorksBridgeService
{
    public bool IsSolidWorksInstalled()
    {
        return Type.GetTypeFromProgID("SldWorks.Application") != null;
    }

    public (string StlPath, string MetadataPath) ConvertWithMetadata(string sldPath)
    {
        var swType = Type.GetTypeFromProgID("SldWorks.Application")
            ?? throw new InvalidOperationException("Máy này chưa cài SolidWorks.");

        dynamic? swApp = null;
        dynamic? swModel = null;

        try
        {
            swApp = Activator.CreateInstance(swType)
                ?? throw new InvalidOperationException("Không thể khởi động SolidWorks.");
            swApp.Visible = false;

            string ext = Path.GetExtension(sldPath).ToLowerInvariant();
            int docType = ext == ".sldasm" ? 2 : 1;
            int errors = 0, warnings = 0;

            swModel = swApp.OpenDoc6(sldPath, docType, 1, "", ref errors, ref warnings);
            if (swModel == null)
                throw new InvalidOperationException($"SolidWorks không mở được file (Mã lỗi: {errors}).");

            string title = swModel.GetTitle();
            swApp.ActivateDoc3(title, true, 0, ref errors);
            swModel.ClearSelection2(true);

            // 1. Trích xuất toàn bộ kích thước & tọa độ 3D từ Feature Tree
            var package = ExtractMetadata(swModel, Path.GetFileName(sldPath));

            // 2. Xuất ra thư mục tạm
            string tempDir = Path.Combine(Path.GetTempPath(), "SolidDocRenderer");
            Directory.CreateDirectory(tempDir);
            string baseName = Path.GetFileNameWithoutExtension(sldPath);
            string tempStl = Path.Combine(tempDir, $"{baseName}.stl");
            string metaPath = Path.Combine(tempDir, $"{baseName}.metadata.json");

            if (File.Exists(tempStl)) File.Delete(tempStl);

            int saveErrors = 0, saveWarnings = 0;
            bool ok = swModel.Extension.SaveAs3(tempStl, 0, 1, null, ref saveErrors, ref saveWarnings);
            if (!ok || !File.Exists(tempStl))
                throw new InvalidOperationException($"Xuất STL thất bại (Mã lỗi: {saveErrors}).");

            // 3. Lưu JSON đi kèm
            var json = JsonSerializer.Serialize(package, new JsonSerializerOptions { WriteIndented = true });
            File.WriteAllText(metaPath, json);

            return (tempStl, metaPath);
        }
        finally
        {
            if (swApp != null && swModel != null)
            {
                try
                {
                    string title = swModel.GetTitle();
                    swApp.CloseDoc(title);
                }
                catch { }
            }
        }
    }

    private static CadMetadataPackage ExtractMetadata(dynamic swModel, string sourceName)
    {
        var package = new CadMetadataPackage { SourceFile = sourceName };
        var seen = new HashSet<string>();

        dynamic? feat = swModel.FirstFeature();
        while (feat != null)
        {
            string featName = feat.Name ?? "";
            string featType = feat.GetTypeName2() ?? "";

            // Bỏ qua các node hệ thống (Origin, Plane, History...)
            if (featType is "HistoryFolder" or "SelectionSetFolder" or "DetailCabinet" or "RefPlane" or "OriginProfileFeature")
            {
                feat = feat.GetNextFeature();
                continue;
            }

            dynamic? dispDim = feat.GetFirstDisplayDimension();
            while (dispDim != null)
            {
                try
                {
                    dynamic dim = dispDim.GetDimension2(0);
                    string dimFullName = dim.FullName ?? "";
                    if (seen.Add(dimFullName))
                    {
                        double sysVal = dim.SystemValue; // mét (linear) hoặc radian (angle)
                        int dimType = dispDim.Type2;     // 0=Linear, 1=Angular, 2=Radial, 3=Diameter

                        // Quy đổi từ mét / radian sang mm / độ
                        string category;
                        string unit;
                        double converted;
                        string display;

                        switch (dimType)
                        {
                            case 1:
                                category = "Angle";
                                unit = "";
                                converted = sysVal * (180.0 / Math.PI);
                                display = $"{converted:0.##}°";
                                break;
                            case 2:
                                category = "Radius";
                                unit = "mm";
                                converted = sysVal * 1000.0;
                                display = $"R{converted:0.##}";
                                break;
                            case 3:
                                category = "Diameter";
                                unit = "mm";
                                converted = sysVal * 1000.0;
                                display = $"Ø{converted:0.##}";
                                break;
                            default:
                                category = featType.Contains("Chamfer", StringComparison.OrdinalIgnoreCase) ? "Chamfer" : "Linear";
                                unit = "mm";
                                converted = sysVal * 1000.0;
                                display = category == "Chamfer" ? $"C{converted:0.##}" : $"{converted:0.##}";
                                break;
                        }

                        // Lấy tọa độ 3D thật của kích thước trên model (đơn vị mét)
                        float px = 0, py = 0, pz = 0;
                        dynamic? ann = dispDim.GetAnnotation();
                        if (ann != null)
                        {
                            object posObj = ann.GetPosition();
                            if (posObj is double[] pos && pos.Length >= 3)
                            {
                                px = (float)pos[0];
                                py = (float)pos[1];
                                pz = (float)pos[2];
                            }
                        }

                        package.Dimensions.Add(new CadDimensionRecord
                        {
                            FeatureName = featName,
                            FeatureType = featType,
                            DimensionName = dim.Name ?? "",
                            DisplayValue = display,
                            Category = category,
                            Unit = unit,
                            RawValue = converted,
                            PosX = px,
                            PosY = py,
                            PosZ = pz
                        });
                    }
                }
                catch { }

                dispDim = feat.GetNextDisplayDimension(dispDim);
            }

            feat = feat.GetNextFeature();
        }

        return package;
    }
}