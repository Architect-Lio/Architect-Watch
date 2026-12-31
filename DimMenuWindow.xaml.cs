using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Architect;

/// <summary>Das kleine Fenster hinter dem DIM-Symbol. Schließt sich beim Klick daneben.</summary>
public partial class DimMenuWindow : Window
{
    private bool _closing;

    public event Action<string>? PageSelected;
    public event Action? EditHotkeys;
    public event Action<LoadoutHotkey>? HotkeyRemoved;

    public DimMenuWindow(Window overlay, List<LoadoutHotkey> hotkeys)
    {
        InitializeComponent();
        Owner = overlay;
        ShowHotkeys(hotkeys);

        Closing += (_, _) => _closing = true;
        Deactivated += (_, _) =>
        {
            if (!_closing) Close();
        };
        PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close();
        };
        Loaded += (_, _) =>
        {
            PlaceBeside(overlay);
            Activate();
        };
    }

    public void ShowHotkeys(List<LoadoutHotkey> hotkeys)
    {
        HotkeyList.ItemsSource = hotkeys.OrderBy(h => h.Name, LoadoutHotkey.NameOrder).ToList();
        EmptyText.Visibility = hotkeys.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// <summary>Rechts neben das Overlay, oder links, wenn dort kein Platz ist.</summary>
    private void PlaceBeside(Window overlay)
    {
        var right = overlay.Left + overlay.ActualWidth + 8;
        var screenRight = SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth;
        var screenBottom = SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight;
        Left = right + ActualWidth <= screenRight ? right : overlay.Left - ActualWidth - 8;
        Top = Math.Max(SystemParameters.VirtualScreenTop, Math.Min(overlay.Top, screenBottom - ActualHeight));
    }

    private void Page_Click(object sender, RoutedEventArgs e)
    {
        var page = (string)((Button)e.OriginalSource).Tag;
        Close();
        PageSelected?.Invoke(page);
    }

    private void Remove_Click(object sender, RoutedEventArgs e) =>
        HotkeyRemoved?.Invoke((LoadoutHotkey)((Button)sender).DataContext);

    private void Edit_Click(object sender, RoutedEventArgs e)
    {
        Close();
        EditHotkeys?.Invoke();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => DragMove();
}
