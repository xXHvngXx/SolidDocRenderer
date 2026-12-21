using HelixToolkit.Geometry;
using HelixToolkit.SharpDX;
using SolidDocRenderer.Models;
using System;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text;

namespace SolidDocRenderer.Services;

public class ModelLoaderService
{
    public ModelLoadResult LoadStl(string filePath)
    {
        var bytes = File.ReadAllBytes(filePath);
        var builder = new MeshBuilder(true, false);

        if (IsBinaryStl(bytes))
            ReadBinaryStl(bytes, builder);
        else
            ReadAsciiStl(filePath, builder);

        var (center, scale) = NormalizeGeometry(builder);

        return new ModelLoadResult
        {
            Geometry = builder.ToMeshGeometry3D(),
            OriginalCenter = center,
            ScaleFactor = scale
        };
    }

    private static bool IsBinaryStl(byte[] data)
    {
        if (data.Length < 84) return false;
        uint triCount = BitConverter.ToUInt32(data, 80);
        return data.Length == 84 + triCount * 50;
    }

    private static void ReadBinaryStl(byte[] data, MeshBuilder builder)
    {
        uint triCount = BitConverter.ToUInt32(data, 80);
        int offset = 84;

        for (uint i = 0; i < triCount; i++)
        {
            // Bỏ qua vector pháp tuyến (12 bytes), đọc 3 đỉnh tam giác
            offset += 12;
            var v1 = ReadVector3(data, ref offset);
            var v2 = ReadVector3(data, ref offset);
            var v3 = ReadVector3(data, ref offset);
            offset += 2; // attribute byte count

            builder.AddTriangle(v1, v2, v3);
        }
    }

    private static Vector3 ReadVector3(byte[] data, ref int offset)
    {
        float x = BitConverter.ToSingle(data, offset);
        float y = BitConverter.ToSingle(data, offset + 4);
        float z = BitConverter.ToSingle(data, offset + 8);
        offset += 12;
        return new Vector3(x, y, z);
    }

    private static void ReadAsciiStl(string filePath, MeshBuilder builder)
    {
        var verts = new Vector3[3];
        int vIndex = 0;

        foreach (var rawLine in File.ReadLines(filePath, Encoding.UTF8))
        {
            var line = rawLine.Trim();
            if (!line.StartsWith("vertex ", StringComparison.OrdinalIgnoreCase)) continue;

            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 4) continue;

            verts[vIndex++] = new Vector3(
                float.Parse(parts[1], CultureInfo.InvariantCulture),
                float.Parse(parts[2], CultureInfo.InvariantCulture),
                float.Parse(parts[3], CultureInfo.InvariantCulture));

            if (vIndex == 3)
            {
                builder.AddTriangle(verts[0], verts[1], verts[2]);
                vIndex = 0;
            }
        }
    }

    private static (Vector3 Center, float Scale) NormalizeGeometry(MeshBuilder builder)
    {
        var positions = builder.Positions;
        if (positions.Count == 0) return (Vector3.Zero, 1f);

        var min = new Vector3(float.MaxValue);
        var max = new Vector3(float.MinValue);

        foreach (var p in positions)
        {
            min = Vector3.Min(min, p);
            max = Vector3.Max(max, p);
        }

        var center = (min + max) * 0.5f;
        var size = max - min;
        float maxDim = MathF.Max(size.X, MathF.Max(size.Y, size.Z));
        float scale = maxDim > 0.0001f ? 4.5f / maxDim : 1f;

        for (int i = 0; i < positions.Count; i++)
        {
            positions[i] = (positions[i] - center) * scale;
        }

        return (center, scale);
    }
}