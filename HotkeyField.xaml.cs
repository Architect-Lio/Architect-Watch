using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Architect;

/// <summary>Ein Tastenkürzel: anklicken und die neue Taste drücken.</summary>
public partial class HotkeyField : UserControl
{
    /// <summary>Wofür eine Taste schon benutzt wird, sonst null.</summary>
    public Func<HotkeyField, string, string?>? UsedBy { get; set; }

    /// <summary>Meldung, warum eine Taste nicht geht. Leer, wenn alles passt.</summary>
    public event Action<string>? Message;

    public HotkeyField() => InitializeComponent();

    public string Label
    {
        get => LabelText.Text;
        set
        {
            LabelText.Text = value;
            AutomationProperties.SetName(KeyBox, value);
            AutomationProperties.SetName(RemoveButton, value + " entfernen");
        }
    }

    public string Value
    {
        get => KeyBox.Text;
        set
        {
            KeyBox.Text = value;
            RemoveButton.Visibility = value.Length > 0 ? Visibility.Visible : Visibility.Hidden;
        }
    }

    public TextBox Box => KeyBox;

    private void Key_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        try
        {
            if (KeyInput.Read(e) is not { } key) return;
            var other = key.Length > 0 ? UsedBy?.Invoke(this, key) : null;
            Message?.Invoke(other == null ? "" : $"{key} ist schon vergeben: {other}");
            if (other == null) Value = key;
        }
        catch (NotSupportedException)
        {
            Message?.Invoke(KeyInput.NotAllowed);
        }
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        Message?.Invoke("");
        Value = "";
    }
}
