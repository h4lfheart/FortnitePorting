using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Material.Icons;

namespace FortnitePorting.Controls;

public partial class IconText : UserControl
{
    [GeneratedStyledProperty(DefaultValue = "")]
    public partial string Text { get; set; }

    [GeneratedStyledProperty]
    public partial MaterialIconKind Icon { get; set; }

    [GeneratedStyledProperty(DefaultValue = 20)]
    public partial int IconSize { get; set; }
    
    public IconText()
    {
        InitializeComponent();
    }
}

public class IconTextExtension(string text, MaterialIconKind icon) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        return new IconText
        {
            Icon = icon,
            Text = text
        };
    }
}