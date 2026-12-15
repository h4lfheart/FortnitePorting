using CUE4Parse.UE4.Assets.Exports.Animation;
using CUE4Parse.UE4.Assets.Exports.Engine;
using CUE4Parse.UE4.Objects.Core.Math;
using CUE4Parse.Utils;
using FortnitePorting.Shared.Extensions;

namespace FortnitePorting.Exporting.Providers;

public static class ExportAssetProviderExtensions
{
    private static readonly List<string> MaleLobbyMontagePaths =
    [
        "FortniteGame/Content/Animation/Game/MainPlayer/Menu/BR/Male_Commando_Idle_01_M",
        "FortniteGame/Content/Animation/Game/MainPlayer/Menu/BR/Male_commando_Idle_2_M",
        "FortniteGame/Plugins/GameFeatures/BRCosmetics/Content/Animation/Game/MainPlayer/Menu/BR/Male_commando_Idle_01_M",
        "FortniteGame/Plugins/GameFeatures/BRCosmetics/Content/Animation/Game/MainPlayer/Menu/BR/Male_commando_Idle_2_M"
    ];

    private static readonly List<string> FemaleLobbyMontagePaths =
    [
        "FortniteGame/Content/Animation/Game/MainPlayer/Menu/BR/Female_Commando_Idle_02_Rebirth_Montage",
        "FortniteGame/Content/Animation/Game/MainPlayer/Menu/BR/Female_Commando_Idle_03_Montage",
        "FortniteGame/Plugins/GameFeatures/BRCosmetics/Content/Animation/Game/MainPlayer/Menu/BR/Female_Commando_Idle_02_Rebirth_Montage"
    ];

    extension(IExportAssetProvider assets)
    {
        public async Task LoadExportAssetsAsync()
        {
            var provider = assets.Provider;
            if (await provider.SafeLoadPackageObjectAsync("/BeanstalkCosmetics/Cosmetics/DataTables/DT_BeanstalkCosmetics_Colors") is UDataTable beanstalkColorTable)
            {
                foreach (var (name, fallback) in beanstalkColorTable.RowMap)
                {
                    var index = int.Parse(name.Text);
                    assets.BeanstalkColors[index] = fallback.GetOrDefault<FColor>("Color");
                }
            }

            if (await provider.SafeLoadPackageObjectAsync("/BeanstalkCosmetics/Cosmetics/DataTables/DT_BeanstalkCosmetics_MaterialTypes") is UDataTable beanstalkMaterialTypesTable)
            {
                foreach (var (name, fallback) in beanstalkMaterialTypesTable.RowMap)
                {
                    var index = int.Parse(name.Text);
                    var color = new FLinearColor();
                    foreach (var property in fallback.Properties)
                    {
                        if (property.Tag is null) continue;

                        var actualName = property.Name.Text.SubstringBefore("_");
                        switch (actualName)
                        {
                            case "Metallic":
                            {
                                color.R = (float) property.Tag.GetValue<double>();
                                break;
                            }
                            case "Roughness":
                            {
                                color.G = (float) property.Tag.GetValue<double>();
                                break;
                            }
                            case "Emissive":
                            {
                                color.B = (float) property.Tag.GetValue<double>();
                                break;
                            }
                        }
                    }

                    assets.BeanstalkMaterialProps[index] = color;
                }
            }

            if (await provider.SafeLoadPackageObjectAsync("/BeanstalkCosmetics/Cosmetics/DataTables/DT_PatternAtlasTextureSlots") is UDataTable beanstalkAtlasSlotsTable)
            {
                foreach (var (name, fallback) in beanstalkAtlasSlotsTable.RowMap)
                {
                    var index = int.Parse(name.Text);
                    foreach (var property in fallback.Properties)
                    {
                        if (property.Tag is null) continue;

                        var actualName = property.Name.Text.SubstringBefore("_");
                        if (!actualName.Equals("UV")) continue;

                        assets.BeanstalkAtlasTextureUVs[index] = property.Tag.GetValue<FVector>();
                    }
                }
            }

            foreach (var path in MaleLobbyMontagePaths)
            {
                assets.MaleLobbyMontages.AddIfNotNull(await provider.SafeLoadPackageObjectAsync<UAnimMontage>(path));
            }

            foreach (var path in FemaleLobbyMontagePaths)
            {
                assets.FemaleLobbyMontages.AddIfNotNull(await provider.SafeLoadPackageObjectAsync<UAnimMontage>(path));
            }
        }
    }
}
