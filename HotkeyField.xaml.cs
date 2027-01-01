using System.Windows;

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

    public static readonly DependencyProperty LabelProperty =
        DependencyProperty.Register(nameof(Label), typeof(string), typeof(HotkeyField), new PropertyMetadata(""));

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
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
            Message?.Invoke(other == null ? "" : Texts.Get("KeyUsed", key, other));
            if (other == null) Value = key;
        }
        catch (NotSupportedException)
        {
            Message?.Invoke(Texts.Get("KeyNotAllowed"));
        }
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        Message?.Invoke("");
        Value = "";
    }
}
