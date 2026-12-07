using System.Windows;
using DebugContextBuilder.Core;
using DebugContextBuilder.Services;

namespace DebugContextBuilder;

/// <summary>
/// Settings dialog: server URL, model, truncation limits, request timeout.
/// Validates input, persists via <see cref="SettingsService"/>, then closes.
/// </summary>
public partial class SettingsWindow : Window
{
    public SettingsWindow()
    {
        InitializeComponent();

        var s = SettingsService.Instance.Current;
        TxtServer.Text = s.ServerBaseUrl;
        TxtModel.Text = s.Model;
        TxtMaxLog.Text = s.MaxLogChars.ToString();
        TxtMaxCode.Text = s.MaxCodeChars.ToString();
        TxtTimeout.Text = s.RequestTimeoutMinutes.ToString();
        ChkStartMinimized.IsChecked = s.StartMinimizedToTray;
    }

    private void OnSave(object sender, RoutedEventArgs e)
    {
        var server = TxtServer.Text.Trim();
        var model = TxtModel.Text.Trim();

        if (server.Length == 0)
        {
            Warn("Server base URL is required.");
            return;
        }

        if (model.Length == 0)
        {
            Warn("Model is required.");
            return;
        }

        if (!int.TryParse(TxtMaxLog.Text.Trim(), out var maxLog) || maxLog < 1)
        {
            Warn("Max log / error chars must be a whole number of 1 or more.");
            return;
        }

        if (!int.TryParse(TxtMaxCode.Text.Trim(), out var maxCode) || maxCode < 1)
        {
            Warn("Max code chars must be a whole number of 1 or more.");
            return;
        }

        if (!int.TryParse(TxtTimeout.Text.Trim(), out var timeout) || timeout < 1)
        {
            Warn("Request timeout must be a whole number of 1 minute or more.");
            return;
        }

        SettingsService.Instance.Save(new AppSettings
        {
            ServerBaseUrl = server,
            Model = model,
            MaxLogChars = maxLog,
            MaxCodeChars = maxCode,
            RequestTimeoutMinutes = timeout,
            StartMinimizedToTray = ChkStartMinimized.IsChecked == true,
        });

        // Close() only (no DialogResult) so this window is safe to show both
        // modally (from MainWindow) and modelessly (via the --settings flag).
        Close();
    }

    private void OnCancel(object sender, RoutedEventArgs e)
    {
        Close();
    }

    private void Warn(string message) =>
        MessageBox.Show(this, message, "Invalid setting", MessageBoxButton.OK, MessageBoxImage.Warning);
}