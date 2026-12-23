using System;
using Avalonia.Data;
using Avalonia.Markup.Xaml;

namespace FortnitePorting.Extensions;

public class FeatureFlagExtension(string key) : MarkupExtension
{
    public Type Type { get; set; } = typeof(bool);
    public object? Default { get; set; }

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var entry = FeatureFlags.GetEntry(key, Type, Default);
        return new Binding(nameof(Services.FeatureFlagEntry.Value))
        {
            Source = entry,
            FallbackValue = entry.DefaultValue,
        };
    }
}
