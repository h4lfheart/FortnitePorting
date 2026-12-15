using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Objects;
using CUE4Parse.UE4.Objects.Core.i18N;

namespace FortnitePorting.Exporting.Styles;

public static class CosmeticVariants
{
    public const string UNIVERSAL_STYLE = "Universal";

    public static string? OptionsName(UObject variant) => variant.ExportType switch
    {
        "FortCosmeticCharacterPartVariant" => "PartOptions",
        "FortCosmeticMaterialVariant" => "MaterialOptions",
        "FortCosmeticParticleVariant" => "ParticleOptions",
        "FortCosmeticMeshVariant" => "MeshOptions",
        "FortCosmeticGameplayTagVariant" => "GenericTagOptions",
        "FortCosmeticRichColorVariant" => "InlineVariant",
        "FortCosmeticMaterialParameterSetVariant" => "MaterialParameterSetChoices",
        "FortCosmeticMorphTargetVariant" => "MorphTargetOptions",
        "FortCosmeticLoadoutTagDrivenVariant" => "Variants",
        _ => null
    };

    public static bool IsColor(UObject variant) => variant.ExportType is "FortCosmeticRichColorVariant" or "FortCosmeticMaterialParameterSetVariant";

    public static bool IsParamSet(UObject variant) => variant.ExportType is "FortCosmeticMaterialParameterSetVariant";

    public static bool HasUniversalStyle(UObject variant) => variant.ExportType is "FortCosmeticLoadoutTagDrivenVariant";

    public static string ChannelName(UObject variant) => variant.GetOrDefault("VariantChannelName", new FText("Style")).Text;

    public static bool IsShown(FStructFallback option) =>
        option.GetOrDefault<FText?>("VariantName") is { } variantName && !variantName.Text.Equals("Empty", StringComparison.OrdinalIgnoreCase);
}
