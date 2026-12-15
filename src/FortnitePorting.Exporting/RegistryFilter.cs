using CUE4Parse.UE4.AssetRegistry.Objects;

namespace FortnitePorting.Exporting;

public record RegistryFilter(string[] ClassNames, string[] AllowNames, string[] HideNames, string[] DisallowedNames, bool LoadHiddenAssets)
{
    public static readonly RegistryFilter Outfits = new(
        ClassNames: ["AthenaCharacterItemDefinition"],
        AllowNames: [],
        HideNames: ["_NPC", "_TBD", "CID_VIP", "_Creative", "_SG"],
        DisallowedNames: ["Bean_", "BeanCharacter"],
        LoadHiddenAssets: true);

    public List<FPartialAssetData> Apply(IEnumerable<FPartialAssetData> assetRegistry)
    {
        var assetDatas = assetRegistry
            .Where(data => ClassNames.Contains(data.AssetClass.Text))
            .ToList();
        assetDatas.RemoveAll(data => data.AssetName.Text.EndsWith("Random", StringComparison.OrdinalIgnoreCase));

        assetDatas.RemoveAll(asset => DisallowedNames.Any(name => asset.PackageName.Text.Contains(name, StringComparison.OrdinalIgnoreCase)));

        if (AllowNames.Length > 0)
        {
            assetDatas.RemoveAll(asset => !AllowNames.Any(name => asset.PackageName.Text.Contains(name, StringComparison.OrdinalIgnoreCase)));
        }

        if (!LoadHiddenAssets)
        {
            assetDatas.RemoveAll(asset => HideNames.Any(name => asset.PackageName.Text.Contains(name, StringComparison.OrdinalIgnoreCase)) || asset.PackageName.Text.Contains("Placeholder", StringComparison.OrdinalIgnoreCase));
        }

        return assetDatas;
    }
}
