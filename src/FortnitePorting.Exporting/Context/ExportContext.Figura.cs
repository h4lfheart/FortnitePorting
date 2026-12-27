using System;
using System.Collections.Generic;
using System.Linq;
using CUE4Parse_Conversion.Dto;
using CUE4Parse_Conversion.Textures;
using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Exports.Material;
using CUE4Parse.UE4.Assets.Exports.SkeletalMesh;
using CUE4Parse.UE4.Assets.Exports.Texture;
using CUE4Parse.UE4.Assets.Objects;
using CUE4Parse.UE4.Objects.UObject;
using CUE4Parse.Utils;
using FortnitePorting.CUE4Parse.Extensions;
using FortnitePorting.CUE4Parse.Models.Fortnite.Enums;
using FortnitePorting.Exporting.Minecraft;
using Serilog;

namespace FortnitePorting.Exporting.Context;

public partial class ExportContext
{
    /// <summary>
    /// Exports a Fortnite Outfit as a local Figura avatar ZIP.
    ///
    /// Mesh DTOs are parsed twice so only one large skeletal-mesh LOD is held
    /// at a time: pass one extracts diffuse materials for the atlas, pass two
    /// converts triangles and UVs after atlas regions are known.
    /// </summary>
    public void ExportFiguraOutfit(UObject outfit, string outputPath)
    {
        ArgumentNullException.ThrowIfNull(outfit);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);

        var characterParts = ResolveOutfitParts(outfit);
        var descriptors = new List<FiguraPartDescriptor>();

        using var atlas = new FiguraTextureAtlasBuilder();

        for (var partIndex = 0; partIndex < characterParts.Length; partIndex++)
        {
            CancellationToken.ThrowIfCancellationRequested();

            var characterPart = characterParts[partIndex];
            var skeletalMesh = characterPart.GetOrDefault<USkeletalMesh?>("SkeletalMesh");
            if (skeletalMesh is null)
                continue;

            var type = characterPart.GetEnumOrDefault("CharacterPartType", EFortCustomPartType.Head);
            var meshKey = $"{skeletalMesh.GetPathName()}::{partIndex}";
            var slotKeys = new Dictionary<int, string>();

            using (var dto = new SkeletalMeshDto(skeletalMesh, FileExportOptions))
            {
                for (var slot = 0; slot < dto.Materials.Length; slot++)
                {
                    var key = $"{meshKey}::material::{slot}";
                    slotKeys[slot] = key;

                    var material = ResolveMaterial(dto.Materials[slot].Material);
                    material = ResolveMaterialOverride(characterPart, slot) ?? material;

                    AddMaterialTexture(atlas, key, material);
                }
            }

            var defaultKey = $"{meshKey}::default";
            atlas.AddSolidColor(defaultKey, null);

            descriptors.Add(new FiguraPartDescriptor(
                DisplayName: $"{outfit.Name}_{type}_{partIndex}",
                Mesh: skeletalMesh,
                PartType: type,
                MaterialKeys: slotKeys,
                DefaultMaterialKey: defaultKey));
        }

        if (descriptors.Count == 0)
            throw new InvalidOperationException($"Outfit '{outfit.Name}' did not contain any exportable skeletal meshes.");

        // Material diffuse maps from Fortnite can be large. The atlas builder
        // downscales oversized inputs and enforces a bounded, power-of-two atlas.
        var atlasResult = atlas.Build();
        var outputParts = new List<FiguraAvatarWriter.MeshPart>(descriptors.Count);

        foreach (var descriptor in descriptors)
        {
            CancellationToken.ThrowIfCancellationRequested();

            using var dto = new SkeletalMeshDto(descriptor.Mesh, FileExportOptions);

            var meshPart = FiguraMeshConverter.Convert(
                dto,
                descriptor.DisplayName,
                descriptor.PartType,
                atlasResult.Width,
                atlasResult.Height,
                remapUv: (materialIndex, normalizedUv) =>
                {
                    var key = descriptor.MaterialKeys.TryGetValue(materialIndex, out var selectedKey)
                        ? selectedKey
                        : descriptor.DefaultMaterialKey;

                    return atlas.GetRegion(key).Map(normalizedUv);
                });

            outputParts.Add(meshPart);
        }

        var blockbenchModel = FiguraAvatarWriter.BuildBlockbenchModel(
            modelName: outfit.Name,
            textureWidth: atlasResult.Width,
            textureHeight: atlasResult.Height,
            texturePng: atlasResult.Png,
            parts: outputParts);

        FiguraAvatarWriter.WriteAvatar(
            outputPath,
            avatarName: outfit.Name,
            blockbenchModel: blockbenchModel);
    }

    private static UObject[] ResolveOutfitParts(UObject outfit)
    {
        var parts = outfit.GetOrDefault("BaseCharacterParts", Array.Empty<UObject>());
        if (parts.Length > 0)
            return parts;

        if (outfit.TryGetValue(out UObject heroDefinition, "HeroDefinition") &&
            heroDefinition.TryGetValue(out UObject[] specializations, "Specializations"))
        {
            var firstSpecialization = specializations.FirstOrDefault();
            if (firstSpecialization is not null)
                return firstSpecialization.GetOrDefault("CharacterParts", Array.Empty<UObject>());
        }

        return parts;
    }

    private static UMaterialInterface? ResolveMaterial(CUE4Parse.UE4.Objects.UObject.FPackageIndex? materialIndex)
    {
        if (materialIndex is { } index && index.TryLoad(out UMaterialInterface material))
            return material;

        return null;
    }

    private static UMaterialInterface? ResolveMaterialOverride(UObject characterPart, int slot)
    {
        var overrides = characterPart.GetOrDefault("MaterialOverrides", Array.Empty<FStructFallback>());
        foreach (var overrideData in overrides)
        {
            var overrideIndex = overrideData.GetOrDefault("MaterialOverrideIndex", -1);
            if (overrideIndex != slot)
                continue;

            var materialPath = overrideData.Get<FSoftObjectPath>("OverrideMaterial");
            if (materialPath.TryLoad(out UMaterialInterface material))
                return material;
        }

        return null;
    }

    private void AddMaterialTexture(FiguraTextureAtlasBuilder atlas, string key, UMaterialInterface? material)
    {
        var parameters = new CMaterialParams2();
        material?.GetParams(parameters, EMaterialDepth.AllLayers);

        var diffuseNames = CMaterialParams2.Diffuse[0]
            .Append(CMaterialParams2.FallbackDiffuse)
            .ToArray();

        if (parameters.TryGetTexture2d(out var diffuseTexture, diffuseNames))
        {
            try
            {
                var decoded = diffuseTexture.Decode(FileExportOptions);
                if (decoded is not null)
                {
                    atlas.AddTexture(key, decoded.ToSkBitmap());
                    return;
                }
            }
            catch (Exception exception)
            {
                Log.Warning(exception, "Could not decode diffuse texture for Figura material {Material}; using its base-color tint", material?.Name ?? "Unknown");
            }
        }

        FLinearColor? diffuseColor = null;
        if (parameters.TryGetLinearColor(out var color, CMaterialParams2.DiffuseColors[0]))
            diffuseColor = color;

        atlas.AddSolidColor(key, diffuseColor);
    }

    private sealed record FiguraPartDescriptor(
        string DisplayName,
        USkeletalMesh Mesh,
        EFortCustomPartType PartType,
        IReadOnlyDictionary<int, string> MaterialKeys,
        string DefaultMaterialKey);
}
