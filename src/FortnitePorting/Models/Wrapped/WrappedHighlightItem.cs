using Avalonia.Media;
using Material.Icons;

namespace FortnitePorting.Models.Wrapped;

public record WrappedHighlightItem(
    MaterialIconKind Icon,
    string Label,
    long Value,
    Color GradientStart,
    Color GradientEnd
);
