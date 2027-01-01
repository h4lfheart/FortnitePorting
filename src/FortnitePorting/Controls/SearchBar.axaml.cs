using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Input;

namespace FortnitePorting.Controls;

public partial class SearchBar : UserControl
{
    [GeneratedStyledProperty(DefaultValue = "")]
    public partial string Text { get; set; }

    [GeneratedStyledProperty(DefaultValue = "")]
    public partial string Watermark { get; set; }

    public static readonly IValueConverter StringNotEmptyConverter =
        new FuncValueConverter<string?, bool>(s => !string.IsNullOrEmpty(s));

    public SearchBar()
    {
        InitializeComponent();
        PART_TextBox.AddHandler(KeyDownEvent, OnTextBoxKeyDown, handledEventsToo: true);
    }

    private void OnTextBoxKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled)
            return;

        RaiseEvent(new KeyEventArgs
        {
            RoutedEvent = KeyDownEvent,
            Source = this,
            Key = e.Key,
            KeyModifiers = e.KeyModifiers
        });
    }

    public void FocusQuery() => PART_TextBox.Focus();

    private void OnClearPressed(object? sender, PointerPressedEventArgs e)
    {
        Text = string.Empty;
        PART_TextBox.Focus();
    }
}
