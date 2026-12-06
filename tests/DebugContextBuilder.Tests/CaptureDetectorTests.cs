using DebugContextBuilder.Core;
using Xunit;

namespace DebugContextBuilder.Tests;

public class CaptureDetectorTests
{
    [Theory]
    [InlineData("error text")]
    [InlineData("x")]
    [InlineData("line1\nline2")]
    public void HasContent_NonBlankText_IsTrue(string text)
    {
        Assert.True(CaptureDetector.HasContent(text));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\t\n")]
    public void HasContent_NullOrBlank_IsFalse(string? text)
    {
        Assert.False(CaptureDetector.HasContent(text));
    }

    [Fact]
    public void DetermineResult_WithText_ReturnsCaptured()
    {
        var result = CaptureDetector.DetermineResult("System.NullReferenceException");
        Assert.Equal(CaptureOutcome.Captured, result.Outcome);
        Assert.Equal("System.NullReferenceException", result.Text);
    }

    [Fact]
    public void DetermineResult_WithEmpty_ReturnsEmpty()
    {
        var result = CaptureDetector.DetermineResult("");
        Assert.Equal(CaptureOutcome.Empty, result.Outcome);
        Assert.Null(result.Text);
    }

    [Fact]
    public void DetermineResult_WithNull_ReturnsEmpty()
    {
        var result = CaptureDetector.DetermineResult(null);
        Assert.Equal(CaptureOutcome.Empty, result.Outcome);
        Assert.Null(result.Text);
    }

    [Fact]
    public void DetermineResult_WithWhitespace_ReturnsEmpty()
    {
        var result = CaptureDetector.DetermineResult("   \n  ");
        Assert.Equal(CaptureOutcome.Empty, result.Outcome);
    }
}