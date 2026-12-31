using System.IO;
using System.Security;
using Microsoft.Win32;

namespace Architect;

/// <summary>Eintrag, mit dem Windows Architect beim Anmelden im Hintergrund startet. Gilt nur für diesen Benutzer.</summary>
public static class Autostart
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string EntryName = "Architect Destiny 2 Overlay";

    /// <summary>
    /// Legt den Eintrag an oder entfernt ihn. Wurde der App-Ordner verschoben, stimmt der Pfad danach wieder.
    /// False, wenn Windows das nicht zulässt.
    /// </summary>
    public static bool Set(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            var command = $"\"{Environment.ProcessPath}\" {App.WaitArgument}";
            if (!enabled) key.DeleteValue(EntryName, throwOnMissingValue: false);
            else if (key.GetValue(EntryName) as string != command) key.SetValue(EntryName, command);
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or SecurityException or IOException)
        {
            return false;
        }
    }
}
