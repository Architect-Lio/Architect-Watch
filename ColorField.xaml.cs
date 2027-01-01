using System.Runtime.InteropServices;
using System.Windows;

using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;

namespace Architect;

/// <summary>Eine Farbe: Name, Farbfläche zum Auswählen und Feld für den Farbwert.</summary>
public partial class ColorField : UserControl
{
    private static readonly int[] CustomColors = Enumerable.Repeat(0xFFFFFF, 16).ToArray();

    public event Action? Changed;

    public ColorField() => InitializeComponent();

    public static readonly DependencyProperty LabelProperty =
        DependencyProperty.Register(nameof(Label), typeof(string), typeof(ColorField), new PropertyMetadata(""));

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public string Value
    {
        get => HexBox.Text.Trim();
        set => HexBox.Text = value;
    }

    public TextBox Box => HexBox;

    public bool IsValid => Look.TryColor(Value, out _);

    private void Hex_Changed(object sender, TextChangedEventArgs e)
    {
        if (!Look.TryColor(Value, out var color)) return; // beim Tippen
        Swatch.Background = new SolidColorBrush(color);
        Changed?.Invoke();
    }

    /// <summary>Öffnet die Farbauswahl von Windows.</summary>
    private void Swatch_Click(object sender, RoutedEventArgs e)
    {
        Look.TryColor(Value, out var color);
        var custom = GCHandle.Alloc(CustomColors, GCHandleType.Pinned);
        try
        {
            var dialog = new ChooseColorData
            {
                Size = Marshal.SizeOf<ChooseColorData>(),
                Owner = new WindowInteropHelper(Window.GetWindow(this)!).Handle,
                Result = color.R | color.G << 8 | color.B << 16,
                CustomColors = custom.AddrOfPinnedObject(),
                Flags = 0x1 | 0x2, // mit der aktuellen Farbe und ganz aufgeklappt öffnen
            };
            if (!ChooseColor(ref dialog)) return;
            Value = $"#{dialog.Result & 0xFF:X2}{dialog.Result >> 8 & 0xFF:X2}{dialog.Result >> 16 & 0xFF:X2}";
        }
        finally
        {
            custom.Free();
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ChooseColorData
    {
        public int Size;
        public IntPtr Owner;
        public IntPtr Instance;
        public int Result;
        public IntPtr CustomColors;
        public int Flags;
        public IntPtr CustomData;
        public IntPtr Hook;
        public IntPtr TemplateName;
    }

    [DllImport("comdlg32.dll", EntryPoint = "ChooseColorW")]
    private static extern bool ChooseColor(ref ChooseColorData data);
}
