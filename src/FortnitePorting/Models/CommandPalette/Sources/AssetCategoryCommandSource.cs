using System.Collections.Generic;
using System.Linq;
using FortnitePorting.Extensions;
using FortnitePorting.Models.CommandPalette;
using FortnitePorting.Services;
using FortnitePorting.Views;
using Material.Icons;

namespace FortnitePorting.Models.CommandPalette.Sources;

public class AssetCategoryCommandSource(
    NavigationService navigation,
    AssetLoaderService assetLoader,
    CUE4ParseService ueParse) : ICommandSource
{
    public IEnumerable<CommandPaletteEntry> GetCommands(string query)
    {
        foreach (var category in assetLoader.Categories)
        {
            var categoryName = category.Category.Description;

            var loaderTypes = category.Loaders
                .Select(loader => loader.Type)
                .Where(type => type is { IsAssetType: true, IsDisabled: false });

            foreach (var type in loaderTypes)
            {
                yield return CreateEntry(type, categoryName);
            }
        }
    }

    private CommandPaletteEntry CreateEntry(EExportType type, string categoryName)
    {
        return new CommandPaletteEntry
        {
            Title = type.Description,
            Subtitle = categoryName,
            Group = ECommandGroup.Assets,
            Icon = MaterialIconKind.Palette,
            IconBitmap = ImageExtensions.AvaresBitmapOrDefault($"avares://FortnitePorting/Assets/FN/{type}.png"),
            IsEnabled = ueParse.FinishedLoading,
            Execute = () => navigation.CreateBuilder<AssetsView>()
                .Select(type)
                .Open()
        };
    }
}
