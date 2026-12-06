using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using DebugContextBuilder.Core;
using DebugContextBuilder.Services;

namespace DebugContextBuilder;

/// <summary>
/// Step 10: browse saved chat sessions (SQLite history under %LOCALAPPDATA%). Open continues
/// a session in a <see cref="ChatWindow"/> (reasoning included, collapsed); Delete removes it.
/// Every store call is wrapped: a broken history database degrades to a status-line message,
/// it never crashes the app.
/// </summary>
public partial class HistoryWindow : Window
{
    private readonly HistoryStore _store = HistoryService.Instance.Store;

    public HistoryWindow()
    {
        InitializeComponent();
        Loaded += (_, _) => Refresh();
    }

    /// <summary>One list row: the summary plus a pre-formatted local-time string.</summary>
    private sealed record SessionRow(long Id, string Title, string Updated, int MessageCount);

    private void Refresh()
    {
        try
        {
            var rows = _store.ListSessions()
                .Select(s => new SessionRow(
                    s.Id,
                    s.Title,
                    s.UpdatedUtc.ToLocalTime().ToString("g"),
                    s.MessageCount))
                .ToList();
            LstHistory.ItemsSource = rows;
            TxtHistoryStatus.Text = rows.Count == 0
                ? "No saved sessions yet — finish a chat with the local AI and it will appear here."
                : $"{rows.Count} session(s).";
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to load the chat history.", ex);
            TxtHistoryStatus.Text = "Could not load history (see log).";
        }

        UpdateButtons();
    }

    private SessionRow? SelectedRow => LstHistory.SelectedItem as SessionRow;

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs e) => UpdateButtons();

    private void UpdateButtons()
    {
        var hasSelection = SelectedRow is not null;
        BtnHistoryOpen.IsEnabled = hasSelection;
        BtnHistoryDelete.IsEnabled = hasSelection;
    }

    private void OnOpenClick(object sender, RoutedEventArgs e) => OpenSelected();

    private void OnDoubleItemClick(object sender, MouseButtonEventArgs e) => OpenSelected();

    private void OpenSelected()
    {
        var row = SelectedRow;
        if (row is null)
        {
            return;
        }

        ChatSession? session;
        try
        {
            session = _store.GetSession(row.Id);
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Failed to open history session {row.Id}.", ex);
            TxtHistoryStatus.Text = "Could not open the session (see log).";
            return;
        }

        if (session is null)
        {
            // Deleted elsewhere (or db reset); just refresh the list.
            TxtHistoryStatus.Text = "That session no longer exists.";
            Refresh();
            return;
        }

        var win = new ChatWindow(session) { Owner = Owner };
        win.Show();
        Close(); // folder-style: opening a session replaces the list
    }

    private void OnDeleteClick(object sender, RoutedEventArgs e)
    {
        var row = SelectedRow;
        if (row is null)
        {
            return;
        }

        try
        {
            _store.DeleteSession(row.Id);
            AppLogger.Info($"History session deleted (id={row.Id}, title='{row.Title}').");
            Refresh(); // refreshes the list AND the status line…
            TxtHistoryStatus.Text = $"Deleted “{row.Title}”."; // …so set the action message after
        }
        catch (Exception ex)
        {
            AppLogger.Error($"Failed to delete history session {row.Id}.", ex);
            Refresh();
            TxtHistoryStatus.Text = "Could not delete the session (see log).";
        }
    }
}