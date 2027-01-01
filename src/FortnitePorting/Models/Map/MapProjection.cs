using System;
using System.Numerics;
using CUE4Parse.UE4.Objects.Core.Math;

namespace FortnitePorting.Models.Map;

public readonly record struct MapUVRect(double MinU, double MinV, double WidthU, double HeightV);

public sealed record MapProjection(double CenterX, double CenterY, double OrthoWidth, bool Rotate90, bool RotateRaw90 = false)
{
    public Vector2 WorldToUV(double worldX, double worldY) => Project(worldX, worldY, Rotate90);

    public Vector2 WorldToRawUV(double worldX, double worldY) => Project(worldX, worldY, RotateRaw90);

    public MapUVRect WorldBoundsToUVRect(FBox bounds)
    {
        var a = WorldToUV(bounds.Min.X, bounds.Min.Y);
        var b = WorldToUV(bounds.Max.X, bounds.Max.Y);

        var minU = Math.Min(a.X, b.X);
        var minV = Math.Min(a.Y, b.Y);
        var widthU = Math.Abs(b.X - a.X);
        var heightV = Math.Abs(b.Y - a.Y);

        return new MapUVRect(minU, minV, widthU, heightV);
    }

    private Vector2 Project(double worldX, double worldY, bool rotate90)
    {
        if (OrthoWidth <= 0) return new Vector2(0.5f, 0.5f);

        var dx = (worldX - CenterX) / OrthoWidth;
        var dy = (worldY - CenterY) / OrthoWidth;

        return rotate90
            ? new Vector2((float)(0.5 + dy), (float)(0.5 - dx))
            : new Vector2((float)(0.5 + dx), (float)(0.5 + dy));
    }
}
