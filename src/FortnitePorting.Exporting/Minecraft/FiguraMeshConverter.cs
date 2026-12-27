using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using CUE4Parse_Conversion.Dto;
using FortnitePorting.CUE4Parse.Models.Fortnite.Enums;

namespace FortnitePorting.Exporting.Minecraft;

/// <summary>
/// Converts the first useful LOD from a Fortnite skeletal mesh DTO into a
/// static Figura mesh. Bone weights are intentionally not baked into a rig yet:
/// the initial milestone is a static outfit model attached to Figura player
/// parent types. Animation and per-bone deformation are separate milestones.
/// </summary>
public static class FiguraMeshConverter
{
    /// <summary>
    /// Converts the DTO's triangle sections into Blockbench mesh data.
    ///
    /// The UV remapper receives the material slot and a normalized Unreal UV.
    /// It must return pixel coordinates inside the final combined atlas.
    /// Without a remapper, UVs are scaled across the full atlas.
    /// </summary>
    public static FiguraAvatarWriter.MeshPart Convert(
        SkeletalMeshDto source,
        string name,
        EFortCustomPartType partType,
        int atlasWidth,
        int atlasHeight,
        Func<int, Vector2, Vector2>? remapUv = null,
        float unrealCentimetersToBlockbenchPixels = 0.16f,
        bool flipV = true,
        bool reverseWinding = false)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        if (atlasWidth <= 0 || atlasHeight <= 0)
            throw new ArgumentOutOfRangeException(nameof(atlasWidth), "Atlas dimensions must be positive.");

        if (!float.IsFinite(unrealCentimetersToBlockbenchPixels) ||
            unrealCentimetersToBlockbenchPixels <= 0f)
            throw new ArgumentOutOfRangeException(nameof(unrealCentimetersToBlockbenchPixels));

        var lod = source.LODs.FirstOrDefault(candidate => !candidate.IsNanite)
            ?? source.LODs.FirstOrDefault()
            ?? throw new InvalidOperationException($"Skeletal mesh '{source.Name}' contains no usable LOD.");

        if (lod.Vertices.Length == 0 || lod.Indices.Length == 0)
            throw new InvalidOperationException($"Skeletal mesh '{source.Name}' has no vertex or index data.");

        var vertices = new List<Vector3>(lod.Vertices.Length);
        foreach (var vertex in lod.Vertices)
        {
            // Unreal: X forward, Y right, Z up.
            // Blockbench/MC player convention: X right, Y up, Z forward.
            var position = new Vector3(
                -(float)vertex.Position.Y,
                (float)vertex.Position.Z,
                (float)vertex.Position.X) * unrealCentimetersToBlockbenchPixels;

            if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z))
                throw new InvalidOperationException($"Skeletal mesh '{source.Name}' contains a non-finite vertex.");

            vertices.Add(position);
        }

        var faces = new List<FiguraAvatarWriter.MeshFace>();
        foreach (var section in lod.Sections)
        {
            if (section.NumFaces <= 0)
                continue;

            if (section.FirstIndex < 0 ||
                section.NumFaces > (lod.Indices.Length - section.FirstIndex) / 3)
                throw new InvalidOperationException(
                    $"Skeletal mesh '{source.Name}' contains an invalid section index range.");

            for (var faceIndex = 0; faceIndex < section.NumFaces; faceIndex++)
            {
                var indexOffset = section.FirstIndex + faceIndex * 3;
                var a = CheckedIndex(lod.Indices[indexOffset], lod.Vertices.Length, source.Name);
                var b = CheckedIndex(lod.Indices[indexOffset + 1], lod.Vertices.Length, source.Name);
                var c = CheckedIndex(lod.Indices[indexOffset + 2], lod.Vertices.Length, source.Name);

                var uvA = ConvertUv(lod.Vertices[a].Uv.U, lod.Vertices[a].Uv.V, section.MaterialIndex);
                var uvB = ConvertUv(lod.Vertices[b].Uv.U, lod.Vertices[b].Uv.V, section.MaterialIndex);
                var uvC = ConvertUv(lod.Vertices[c].Uv.U, lod.Vertices[c].Uv.V, section.MaterialIndex);

                var indices = reverseWinding ? new[] { a, c, b } : new[] { a, b, c };
                var uvs = reverseWinding ? new[] { uvA, uvC, uvB } : new[] { uvA, uvB, uvC };
                faces.Add(new FiguraAvatarWriter.MeshFace(indices, uvs));
            }
        }

        if (faces.Count == 0)
            throw new InvalidOperationException($"Skeletal mesh '{source.Name}' has no triangles in its selected LOD.");

        return new FiguraAvatarWriter.MeshPart(
            Name: name,
            ParentType: MapParentType(partType),
            Vertices: vertices,
            Faces: faces);

        Vector2 ConvertUv(float u, float v, int materialIndex)
        {
            if (!float.IsFinite(u) || !float.IsFinite(v))
                throw new InvalidOperationException($"Skeletal mesh '{source.Name}' contains a non-finite UV coordinate.");

            var normalized = new Vector2(u, flipV ? 1f - v : v);
            var pixel = remapUv is null
                ? new Vector2(normalized.X * atlasWidth, normalized.Y * atlasHeight)
                : remapUv(materialIndex, normalized);

            if (!float.IsFinite(pixel.X) || !float.IsFinite(pixel.Y))
                throw new InvalidOperationException($"The UV remapper returned a non-finite coordinate for '{source.Name}'.");

            return pixel;
        }
    }

    private static int CheckedIndex(uint value, int vertexCount, string meshName)
    {
        if (value >= vertexCount)
            throw new InvalidOperationException(
                $"Skeletal mesh '{meshName}' contains triangle index {value} outside its {vertexCount} vertices.");

        return checked((int)value);
    }

    private static string MapParentType(EFortCustomPartType partType) => partType switch
    {
        EFortCustomPartType.Head => "Head",
        EFortCustomPartType.Face => "Head",
        EFortCustomPartType.Hat => "Head",
        EFortCustomPartType.Body => "Body",
        EFortCustomPartType.Backpack => "Body",
        EFortCustomPartType.MiscOrTail => "Body",
        EFortCustomPartType.Gameplay => "Body",
        _ => throw new ArgumentOutOfRangeException(nameof(partType), partType, "Unsupported Fortnite character part type.")
    };
}
