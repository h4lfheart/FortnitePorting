using System.ComponentModel;

namespace FortnitePorting.Models.CommandPalette;

public enum ECommandGroup
{
    [Description("Navigate")]
    Navigate,

    [Description("Settings")]
    Settings,

    [Description("Plugins")]
    Plugins,

    [Description("Assets")]
    Assets
}
