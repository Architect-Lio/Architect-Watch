using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Input;

namespace Architect;

/// <summary>Zeigt vor dem Öffnen des Formulars auf GitHub, was die App dort einträgt.</summary>
public partial class FeedbackWindow : Window
{
    private readonly string _page;

    /// <summary>Report ist der Text für einen Fehlerbericht, null steht für einen Wunsch.</summary>
    public FeedbackWindow(Window owner, string? report)
    {
        InitializeComponent();
        Owner = owner;
        Title = Texts.Get(report == null ? "FeedbackIdea" : "FeedbackBug");
        ReportBox.Text = report ?? $"Architect {UpdateCheck.Current}";
        _page = report == null ? Feedback.IdeaPage() : Feedback.BugPage(report);
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            Process.Start(new ProcessStartInfo(_page) { UseShellExecute = true });
            Close();
        }
        catch (Win32Exception ex)
        {
            ErrorText.Text = new Message("BrowserFailed", ex).ToString();
        }
    }

    private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => DragMove();
}
