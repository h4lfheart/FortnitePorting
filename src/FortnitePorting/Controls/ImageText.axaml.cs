using System;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Markup.Xaml;
using Avalonia.Media;

namespace FortnitePorting.Controls;

public partial class ImageText : UserControl
{
    [GeneratedStyledProperty(DefaultValue = "")]
    public partial string Text { get; set; }

    [GeneratedStyledProperty]
    public partial IImage Image { get; set; }

    [GeneratedStyledProperty(DefaultValue = 20)]
    public partial int ImageSize { get; set; }
    
    public ImageText()
    {
        InitializeComponent();
    }
}

public class ImageTextExtension(string text, IImage image) : MarkupExtension
{
    public override object ProvideValue(IServiceProvider serviceProvider)
    {
        return new ImageText
        {
            Image = image,
            Text = text
        };
    }
}