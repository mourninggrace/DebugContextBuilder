namespace DebugContextBuilder.Core;

/// <summary>Outcome of a "capture the selected text" operation.</summary>
public enum CaptureOutcome
{
    /// <summary>New text was placed on the clipboard and captured.</summary>
    Captured,

    /// <summary>Nothing was copied (no selection, or the copy produced no text).</summary>
    Empty,
}

/// <summary>Immutable result of a capture attempt.</summary>
public sealed record CaptureResult
{
    public CaptureOutcome Outcome { get; }
    public string? Text { get; }

    private CaptureResult(CaptureOutcome outcome, string? text)
    {
        Outcome = outcome;
        Text = text;
    }

    public static CaptureResult Success(string text) => new(CaptureOutcome.Captured, text);

    public static CaptureResult NoText() => new(CaptureOutcome.Empty, null);
}

/// <summary>
/// Pure decision logic for clipboard capture, kept free of WPF/Win32 so it can be
/// unit tested. The capture flow clears the clipboard, injects Ctrl+C, then polls;
/// this decides whether the polled text counts as captured content.
/// </summary>
public static class CaptureDetector
{
    /// <summary>True when the polled clipboard text is real, non-blank content.</summary>
    public static bool HasContent(string? text) => !string.IsNullOrWhiteSpace(text);

    /// <summary>Maps the final polled clipboard text to a <see cref="CaptureResult"/>.</summary>
    public static CaptureResult DetermineResult(string? polledText) =>
        HasContent(polledText) ? CaptureResult.Success(polledText!) : CaptureResult.NoText();
}