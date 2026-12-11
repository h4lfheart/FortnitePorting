namespace FortnitePorting.Updater.Models;

internal readonly record struct SwapRequest(int Pid, string Source, string Target, bool Elevated);
