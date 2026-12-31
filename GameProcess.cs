using System.Diagnostics;

namespace Architect;

/// <summary>Schaut nur in der Prozessliste von Windows nach dem Namen. Das Spiel selbst wird nie geöffnet oder gelesen.</summary>
public static class GameProcess
{
    private const string Name = "destiny2";

    public static bool IsRunning() => Ids().Count > 0;

    /// <summary>True, wenn die Prozessnummer zu Destiny 2 gehört.</summary>
    public static bool Owns(uint id) => Ids().Contains((int)id);

    private static List<int> Ids()
    {
        var ids = new List<int>();
        foreach (var process in Process.GetProcessesByName(Name))
            using (process) ids.Add(process.Id);
        return ids;
    }
}
