using System.Collections.Generic;
using FortnitePorting.Models.CommandPalette;

namespace FortnitePorting.Models.CommandPalette.Sources;

public interface ICommandSource
{
    IEnumerable<CommandPaletteEntry> GetCommands(string query);
}
