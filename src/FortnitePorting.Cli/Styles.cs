using CUE4Parse.UE4.Assets.Exports;
using CUE4Parse.UE4.Assets.Objects;
using CUE4Parse.UE4.Objects.Core.i18N;
using CUE4Parse.UE4.Objects.GameplayTags;
using CUE4Parse.Utils;
using FortnitePorting.Exporting.Styles;
using Serilog;

namespace FortnitePorting.Cli;

public record StyleOption(string Key, string Name, FStructFallback Data);

public record StyleChannel(string Key, string Name, StyleOption[] Options);

public static class Styles
{
    public static List<StyleChannel> Of(UObject asset) => asset.GetOrDefault("ItemVariants", Array.Empty<UObject>())
        .Select(variant =>
        {
            var name = CosmeticVariants.ChannelName(variant);
            return new StyleChannel(Key(variant.GetOrDefault<FGameplayTag>("VariantChannelTag"), name), name, Options(variant));
        })
        .ToList();

    public static ExportStyleBase[] Select(List<StyleChannel> channels, IReadOnlyDictionary<string, string> chosen)
    {
        if (chosen.Keys.FirstOrDefault(key => !channels.Any(channel => channel.Key.Equals(key, StringComparison.OrdinalIgnoreCase))) is { } unknownKey)
            throw new ArgumentException($"No style channel {unknownKey}: it has {string.Join(", ", channels.Select(channel => channel.Key))}");

        var styles = new List<ExportStyleBase>();
        foreach (var channel in channels)
        {
            var key = chosen.FirstOrDefault(pair => pair.Key.Equals(channel.Key, StringComparison.OrdinalIgnoreCase)).Value;
            if (channel.Options.Length == 0)
            {
                if (key is not null) Log.Warning("Style channel {Channel} can't be chosen yet: {Style} is left out", channel.Key, key);
                continue;
            }

            var option = key is null
                ? channel.Options[0]
                : channel.Options.FirstOrDefault(option => option.Key.Equals(key, StringComparison.OrdinalIgnoreCase))
                  ?? throw new ArgumentException($"No style {key} in {channel.Key}: it has {string.Join(", ", channel.Options.Select(option => option.Key))}");

            styles.Add(new ExportStructStyle { StyleData = option.Data });
        }

        return styles.ToArray();
    }

    private static StyleOption[] Options(UObject variant)
    {
        if (CosmeticVariants.IsColor(variant) || CosmeticVariants.OptionsName(variant) is not { } optionsName) return [];

        var variantOptions = variant.GetOrDefault(optionsName, Array.Empty<FStructFallback>());
        if (variantOptions.Length == 0) return [];

        var options = variantOptions
            .Where(CosmeticVariants.IsShown)
            .Select(option =>
            {
                var name = option.Get<FText>("VariantName").Text;
                return new StyleOption(Key(option.GetOrDefault<FGameplayTag>("CustomizationVariantTag"), name), name, option);
            });

        if (CosmeticVariants.HasUniversalStyle(variant))
            options = options.Prepend(new StyleOption(CosmeticVariants.UNIVERSAL_STYLE, CosmeticVariants.UNIVERSAL_STYLE, new FStructFallback()));

        return options.ToArray();
    }

    private static string Key(FGameplayTag tag, string name)
    {
        if (!tag.IsValid()) return name;

        var tagName = tag.TagName.Text;
        return tagName.StartsWith("Cosmetics.Variant.") ? tagName.SubstringAfter("Cosmetics.Variant.").SubstringAfter('.') : tagName.SubstringAfterLast('.');
    }
}
