using System.ComponentModel;

namespace FortnitePorting.Models.CommandPalette;

public enum ECommandGroup
{
    [Description("Navigate")]
    Navigate,
    
    [Description("Assets")]
    Assets,
    
    [Description("Plugins")]
    Plugins,
    
    [Description("Settings")]
    Settings,

    [Description("Utilities")]
    Utilities,

}
