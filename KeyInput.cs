using System.Windows.Input;

namespace Architect;

/// <summary>Liest eine gedrückte Taste für ein Feld, in dem man Tastenkürzel festlegt.</summary>
public static class KeyInput
{
    public const string NotAllowed = "Nimm eine F-Taste, den Ziffernblock oder eine Kombination mit Strg oder Alt.";

    /// <summary>
    /// Das Kürzel, "" zum Entfernen oder null, wenn noch nichts Fertiges gedrückt ist.
    /// Löst eine NotSupportedException aus, wenn die Taste nicht geht. Einfache Buchstaben würden sonst im Spiel fehlen.
    /// </summary>
    public static string? Read(KeyEventArgs e)
    {
        var key = e.Key == Key.System ? e.SystemKey : e.Key;
        var modifiers = Keyboard.Modifiers;
        if (key is Key.Tab or Key.Escape && modifiers == ModifierKeys.None) return null;
        e.Handled = true;
        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt or Key.LeftShift or Key.RightShift
            or Key.LWin or Key.RWin) return null;
        if (key is Key.Delete or Key.Back && modifiers == ModifierKeys.None) return "";
        return new KeyGestureConverter().ConvertToInvariantString(new KeyGesture(key, modifiers));
    }
}
