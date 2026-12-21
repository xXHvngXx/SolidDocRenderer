using System.Collections.Generic;
using System.Numerics;

namespace SolidDocRenderer.Models;

public class CadDimensionRecord
{
    public string FeatureName { get; set; } = "";
    public string FeatureType { get; set; } = "";
    public string DimensionName { get; set; } = "";
    public string DisplayValue { get; set; } = "";
    public string Category { get; set; } = "Linear"; // Diameter, Radius, Angle, Linear, Thread, Chamfer
    public string Unit { get; set; } = "mm";
    public double RawValue { get; set; }

    // Tọa độ gốc (mét) trong không gian SolidWorks
    public float PosX { get; set; }
    public float PosY { get; set; }
    public float PosZ { get; set; }
}

public class CadMetadataPackage
{
    public string SourceFile { get; set; } = "";
    public List<CadDimensionRecord> Dimensions { get; set; } = new();
}

public class ModelLoadResult
{
    public HelixToolkit.SharpDX.MeshGeometry3D Geometry { get; set; } = null!;
    public Vector3 OriginalCenter { get; set; }
    public float ScaleFactor { get; set; } = 1f;
}