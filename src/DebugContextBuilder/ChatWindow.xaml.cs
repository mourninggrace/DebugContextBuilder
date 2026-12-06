using System.Collections.ObjectModel;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using DebugContextBuilder.Core;
using DebugContextBuilder.Services;

namespace DebugContextBuilder;

/// <summary>
/// Step 9: chat window for the LOCAL llama.cpp server. Streams the answer as it arrives and
/// shows the model's reasoning in a collapsed section (AGENTS.md: reasoning_content is shown
/// separately from the answer). One request at a time; Cancel works at any point; the 15-minute
/// timeout is enforced by <see cref="LlmClient"/>. Follow-up questions keep the conversation
/// history (system prompt + all turns). Never blocks the UI thread.
/// Step 10: every completed turn is saved to the SQLite history; a window can also be opened
/// from <see cref="HistoryWindow"/> to continue a saved session (reasoning included).
/// </summary>
public partial class ChatWindow : Window
{
    private readonly ObservableCollection<ChatMessage> _history = new();
    private readonly HistoryStore _store = HistoryService.Instance.Store;
    private CancellationTokenSource? _cts;
    private bool _isStreaming;

    /// <summary>0 until the session has been saved at least once (then the database id).</summary>
    private long _sessionId;

    private string? _sessionTitle;
    private DateTime _sessionCreatedUtc;

    /// <summary>
    /// Incremented for every send and again when a send finishes. Delta callbacks marshal UI
    /// updates with Dispatcher.BeginInvoke, which can land AFTER the stream has already
    /// completed (and after the final "Done" status was set). Any lambda whose generation no
    /// longer matches is stale and must not touch the UI — otherwise it would overwrite the
    /// final status with "Answering…".
    /// </summary>
    private int _streamGeneration;

    /// <summary>New conversation: the prompt is the first user turn and is sent immediately.</summary>
    public ChatWindow(string initialPrompt)
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Closed += OnClosed;

        _history.Add(new ChatMessage(ChatRole.User, initialPrompt));
    }

    /// <summary>
    /// Reopen a saved session (step 10): the whole conversation is shown (reasoning in
    /// collapsed expanders) and follow-up questions continue it. Nothing is sent automatically.
    /// </summary>
    public ChatWindow(ChatSession session)
    {
        InitializeComponent();
        Loaded += OnLoaded;
        Closed += OnClosed;

        foreach (var message in session.Messages)
        {
            _history.Add(message);
        }

        _sessionId = session.Id;
        _sessionTitle = session.Title;
        _sessionCreatedUtc = session.CreatedUtc;
    }

    private async void OnLoaded(object? sender, RoutedEventArgs e)
    {
        if (_sessionId != 0)
        {
            // Reopened session: render everything, wait for the user. Enable the input —
            // BtnSend starts disabled in XAML and only the live-send path enables it.
            SetStreamingUi(false);
            foreach (var message in _history)
            {
                AddTurnView(message);
            }

            TxtChatStatus.Text =
                $"Session loaded ({_history.Count} messages). Ask a follow-up, or close this window.";
            return;
        }

        AddTurnView(_history[^1]); // user turn
        await SendAsync();
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        _cts?.Cancel(); // never leave a request running behind a closed window
    }

    // ---- sending ---------------------------------------------------------------------------

    private async void OnSendClick(object sender, RoutedEventArgs e) => await SendFromInputAsync();

    private async void OnFollowUpKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
        {
            await SendFromInputAsync();
        }
    }

    private async Task SendFromInputAsync()
    {
        if (_isStreaming)
        {
            return;
        }

        var text = TxtFollowUp.Text.Trim();
        if (text.Length == 0)
        {
            return;
        }

        TxtFollowUp.Clear();
        _history.Add(new ChatMessage(ChatRole.User, text));
        AddTurnView(_history[^1]);
        await SendAsync();
    }

    private async Task SendAsync()
    {
        _isStreaming = true;
        int generation = ++_streamGeneration; // invalidates any older turn's queued UI lambdas
        SetStreamingUi(true);

        var answer = new StringBuilder();
        var reasoning = new StringBuilder();
        var turnView = AddTurnView(null); // assistant turn, filled while streaming

        _cts = new CancellationTokenSource();
        try
        {
            // Fully async I/O — no Task.Run needed; the delta callback marshals to the UI
            // thread itself.
            await LlmClient.StreamChatAsync(
                _history.ToList(),
                SettingsService.Instance.Current.ServerBaseUrl,
                SettingsService.Instance.Current.Model,
                delta =>
                {
                    if (delta.ReasoningContent is { } r)
                    {
                        reasoning.Append(r);
                    }

                    if (delta.Content is { } c)
                    {
                        answer.Append(c);
                    }

                    // Marshal UI updates back to the UI thread. The generation check guards
                    // against a queued lambda running after this turn already finished (the
                    // dispatcher does not guarantee it runs before the completion code below).
                    Dispatcher.BeginInvoke(() =>
                    {
                        if (generation != _streamGeneration)
                        {
                            return;
                        }

                        if (delta.ReasoningContent is not null)
                        {
                            turnView.ReasoningText.Text = reasoning.ToString();
                        }

                        if (delta.Content is not null)
                        {
                            turnView.AnswerText.Text = answer.ToString();
                            ScrollConversationToEnd();
                        }

                        TxtChatStatus.Text =
                            $"Answering… {answer.Length} characters (reasoning {reasoning.Length} characters).";
                    });
                },
                _cts.Token);

            // Keep the reasoning with the assistant turn so a reopened session shows it too.
            // (It is NEVER sent back to the model — LlmRequestBuilder only serializes
            // role + content, which keeps follow-up prompts small on the slow local model.)
            _history.Add(new ChatMessage(
                ChatRole.Assistant,
                answer.ToString(),
                reasoning.Length > 0 ? reasoning.ToString() : null));
            TxtChatStatus.Text = $"Done — {answer.Length} characters.";
            AppLogger.Info($"Chat turn completed ({answer.Length} chars of answer, {reasoning.Length} chars of reasoning).");
            PersistSession();

            // Step 11: the local model can take minutes; if the user switched away meanwhile,
            // tell them the answer is ready (no balloon when they are already watching).
            TrayService.Instance.ShowNotificationWhenDistracted(
                this,
                "Answer ready",
                $"The local AI answered ({answer.Length} characters). Open the chat window to read it.");
        }
        catch (OperationCanceledException)
        {
            TxtChatStatus.Text = "Cancelled.";
            AppLogger.Info("Chat request cancelled by the user.");
        }
        catch (LlmServerUnavailableException ex)
        {
            // The copy-to-clipboard path in MainWindow is the fallback; say so here too.
            TxtChatStatus.Text = ex.Message;
            AppLogger.Error("Chat request failed.", ex);
            TrayService.Instance.ShowNotificationWhenDistracted(
                this,
                "Local AI server unreachable",
                "The local LLM server did not answer. \"Copy prompt\" in the chat window still works.");
        }
        catch (Exception ex)
        {
            TxtChatStatus.Text = $"Request failed: {ex.Message} (see log).";
            AppLogger.Error("Chat request failed unexpectedly.", ex);
            TrayService.Instance.ShowNotificationWhenDistracted(
                this,
                "Chat request failed",
                "The request failed — see the chat window and app.log for details.");
        }
        finally
        {
            // Invalidate any delta UI lambdas still queued for this turn so they cannot
            // overwrite the final status ("Done —", "Cancelled." or the error message).
            _streamGeneration++;
            _isStreaming = false;
            SetStreamingUi(false);
            _cts?.Dispose();
            _cts = null;
        }
    }

    private void OnCancelClick(object sender, RoutedEventArgs e)
    {
        _cts?.Cancel();
    }

    // ---- history (step 10) ------------------------------------------------------------------

    /// <summary>
    /// Saves the conversation to SQLite after every completed turn. The first save creates
    /// the session (title derived from the first prompt via <see cref="SessionTitle"/>);
    /// later saves update it. Failures are logged and shown in the status line — a broken
    /// history database must never take the chat down with it.
    /// </summary>
    private void PersistSession()
    {
        try
        {
            if (_sessionId == 0)
            {
                _sessionTitle = SessionTitle.FromPrompt(
                    _history.Count > 0 ? _history[0].Content : null);
                _sessionCreatedUtc = DateTime.UtcNow;
            }

            var saved = _store.SaveSession(new ChatSession
            {
                Id = _sessionId,
                Title = _sessionTitle ?? SessionTitle.Untitled,
                CreatedUtc = _sessionCreatedUtc,
                UpdatedUtc = DateTime.UtcNow,
                Model = SettingsService.Instance.Current.Model,
                Messages = _history.ToList(),
            });

            _sessionId = saved.Id;
            AppLogger.Info(
                $"Session saved to history (id={_sessionId}, {_history.Count} messages, title='{saved.Title}').");
        }
        catch (Exception ex)
        {
            AppLogger.Error("Failed to save the chat session to history.", ex);
            TxtChatStatus.Text = "Done — but saving to history failed (see log).";
            TrayService.Instance.ShowNotificationWhenDistracted(
                this,
                "History save failed",
                "The chat finished but could not be saved to history (see log).");
        }
    }

    // ---- UI plumbing -----------------------------------------------------------------------

    private void SetStreamingUi(bool streaming)
    {
        BtnSend.IsEnabled = !streaming;
        BtnCancel.Visibility = streaming ? Visibility.Visible : Visibility.Collapsed;
        TxtFollowUp.IsEnabled = !streaming;
        if (streaming)
        {
            TxtChatStatus.Text = "Thinking… (the local model can take a while)";
        }
    }

    private FoldedTurn AddTurnView(ChatMessage? message)
    {
        var turn = new FoldedTurn();

        if (message is not null)
        {
            turn.RoleText.Text = message.Role == ChatRole.User ? "You" : "Assistant";
            turn.AnswerText.Text = message.Content;
            if (!string.IsNullOrEmpty(message.Reasoning))
            {
                // Saved turn from history: show its reasoning in a collapsed expander,
                // exactly like a live turn gets while streaming.
                turn.ReasoningText.Text = message.Reasoning;
                turn.ReasoningExpander.Header = "Reasoning (hidden — click to expand)";
                turn.ReasoningExpander.IsExpanded = false;
                turn.ReasoningExpander.Visibility = Visibility.Visible;
            }
            else
            {
                turn.ReasoningExpander.Visibility = Visibility.Collapsed;
            }
        }
        else
        {
            turn.RoleText.Text = "Assistant";
            turn.ReasoningExpander.Header = "Reasoning (hidden — click to expand)";
            turn.ReasoningExpander.IsExpanded = false;
        }

        ConversationPanel.Children.Add(turn.Root);
        ScrollConversationToEnd();
        return turn;
    }

    private void ScrollConversationToEnd()
    {
        // Scroll after layout so the newest text stays visible.
        ConversationPanel.UpdateLayout();
        ConversationScroller.ScrollToEnd();
    }

    /// <summary>Controls for one conversation turn (user text, or streaming assistant text).</summary>
    private sealed class FoldedTurn
    {
        public Border Root { get; }
        public TextBlock RoleText { get; }
        public TextBlock AnswerText { get; }
        public TextBlock ReasoningText { get; }
        public Expander ReasoningExpander { get; }

        public FoldedTurn()
        {
            RoleText = new TextBlock
            {
                FontWeight = FontWeights.SemiBold,
                Foreground = (Brush)Application.Current.Resources["TextMutedBrush"],
                Margin = new Thickness(0, 0, 0, 2),
            };
            AnswerText = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Foreground = (Brush)Application.Current.Resources["TextPrimaryBrush"],
                FontFamily = new FontFamily("Consolas"),
                FontSize = 12,
            };
            ReasoningText = new TextBlock
            {
                TextWrapping = TextWrapping.Wrap,
                Foreground = (Brush)Application.Current.Resources["TextMutedBrush"],
                FontFamily = new FontFamily("Consolas"),
                FontSize = 11,
            };
            ReasoningExpander = new Expander
            {
                Content = ReasoningText,
                Margin = new Thickness(0, 6, 0, 0),
                IsExpanded = false,
            };

            var stack = new StackPanel();
            stack.Children.Add(RoleText);
            stack.Children.Add(AnswerText);
            stack.Children.Add(ReasoningExpander);

            Root = new Border
            {
                BorderBrush = (Brush)Application.Current.Resources["BorderBrush"],
                BorderThickness = new Thickness(1),
                Background = (Brush)Application.Current.Resources["PanelBackgroundBrush"],
                Padding = new Thickness(10),
                Margin = new Thickness(0, 0, 0, 8),
                Child = stack,
            };
        }
    }
}