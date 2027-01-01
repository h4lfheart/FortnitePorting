using System;
using Avalonia.Markup.Xaml;
using Avalonia.Media;
using Material.Icons;

namespace FortnitePorting.Extensions;

public class MaterialKindToGeometry : MarkupExtension
{
    private readonly MaterialIconKind EnumValue;

    public MaterialKindToGeometry(MaterialIconKind enumValue)
    {
        EnumValue = enumValue;
    }

    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        var geometry = Geometry.Parse(MaterialIconDataProvider.GetData(EnumValue));
        geometry.Transform = new ScaleTransform(0.5, 0.5);
        return geometry;
    }
}
