using DebugContextBuilder.Core;
using Xunit;

namespace DebugContextBuilder.Tests;

public class ErrorParserTests
{
    // ---- Blank / degenerate input ----------------------------------------------------

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\n\t  \n")]
    public void Parse_BlankInput_ReturnsUnknown(string? input)
    {
        var result = ErrorParser.Parse(input);

        Assert.Equal(ErrorLanguage.Unknown, result.Language);
        Assert.False(result.HasStructure);
        Assert.Null(result.ErrorType);
        Assert.Null(result.Message);
        Assert.Null(result.FilePath);
        Assert.Null(result.LineNumber);
        Assert.Empty(result.StackTrace);
    }

    [Fact]
    public void Parse_PreservesRawText()
    {
        const string input = "boom";
        var result = ErrorParser.Parse(input);
        Assert.Equal(input, result.RawText);
    }

    // ---- C# ---------------------------------------------------------------------------

    [Fact]
    public void Parse_CSharp_FullExceptionWithFileLineAndStack()
    {
        const string input = """
            Unhandled exception. System.NullReferenceException: Object reference not set to an instance of an object.
               at MyApp.Program.Main() in C:\src\App\Program.cs:line 42
               at System.RuntimeMethodHandle.InvokeMethod(Object target, Void** arguments, Signature sig, Boolean isConstructor)
            """;

        var result = ErrorParser.Parse(input);

        Assert.Equal(ErrorLanguage.CSharp, result.Language);
        Assert.Equal("System.NullReferenceException", result.ErrorType);
        Assert.Equal("Object reference not set to an instance of an object.", result.Message);
        Assert.Equal(@"C:\src\App\Program.cs", result.FilePath);
        Assert.Equal(42, result.LineNumber);
        Assert.Equal(2, result.StackTrace.Count);
        Assert.Contains(result.StackTrace, f => f.Contains("MyApp.Program.Main"));
        Assert.True(result.HasStructure);
    }

    [Fact]
    public void Parse_CSharp_ExceptionAndStackWithoutFileLine()
    {
        const string input = """
            System.InvalidOperationException: Sequence contains no elements
               at System.Linq.Enumerable.First[TSource](IEnumerable`1 source)
            """;

        var result = ErrorParser.Parse(input);

        Assert.Equal(ErrorLanguage.CSharp, result.Language);
        Assert.Equal("System.InvalidOperationException", result.ErrorType);
        Assert.Equal("Sequence contains no elements", result.Message);
        Assert.Null(result.FilePath);
        Assert.Null(result.LineNumber);
        Assert.Single(result.StackTrace);
    }

    [Fact]
    public void Parse_CSharp_UnixStylePath()
    {
        const string input = """
            System.IO.FileNotFoundException: gone
               at App.Run() in /home/app/Program.cs:line 7
            """;

        var result = ErrorParser.Parse(input);

        Assert.Equal(ErrorLanguage.CSharp, result.Language);
        Assert.Equal("/home/app/Program.cs", result.FilePath);
        Assert.Equal(7, result.LineNumber);
    }

    // ---- Python ----------------------------------------------------------------------

    [Fact]
    public void Parse_Python_Traceback()
    {
        const string input = """
            Traceback (most recent call last):
              File "app.py", line 42, in main
                do_stuff()
              File "lib.py", line 10, in helper
                raise ValueError("bad value")
            ValueError: bad value
            """;

        var result = ErrorParser.Parse(input);

        Assert.Equal(ErrorLanguage.Python, result.Language);
        Assert.Equal("ValueError", result.ErrorType);
        Assert.Equal("bad value", result.Message);
        // The deepest frame is where it was raised.
        Assert.Equal("lib.py", result.FilePath);
        Assert.Equal(10, result.LineNumber);
        Assert.Empty(result.StackTrace);
        Assert.True(result.HasStructure);
    }

    [Fact]
    public void Parse_Python_ErrorWithNoMessage()
    {
        const string input = """
            Traceback (most recent call last):
              File "x.py", line 1, in <module>
                raise KeyboardInterrupt
            KeyboardInterrupt
            """;

        var result = ErrorParser.Parse(input);

        Assert.Equal(ErrorLanguage.Python, result.Language);
        Assert.Equal("KeyboardInterrupt", result.ErrorType);
        Assert.Null(result.Message);
        Assert.Equal("x.py", result.FilePath);
        Assert.Equal(1, result.LineNumber);
    }

    // ---- JavaScript ------------------------------------------------------------------

    [Fact]
    public void Parse_JavaScript_NodeStack()
    {
        const string input = """
            TypeError: Cannot read properties of undefined (reading 'foo')
                at myFunc (/app/src/file.js:10:5)
                at Object.<anonymous> (/app/src/file.js:20:1)
                at Module._compile (node:internal/modules/cjs/loader:1105:14)
            """;

        var result = ErrorParser.Parse(input);

        Assert.Equal(ErrorLanguage.JavaScript, result.Language);
        Assert.Equal("TypeError", result.ErrorType);
        Assert.Equal("Cannot read properties of undefined (reading 'foo')", result.Message);
        Assert.Equal("/app/src/file.js", result.FilePath);
        Assert.Equal(10, result.LineNumber);
        Assert.Equal(3, result.StackTrace.Count);
        Assert.True(result.HasStructure);
    }

    [Fact]
    public void Parse_JavaScript_UncaughtReferenceError()
    {
        const string input = """
            Uncaught ReferenceError: foo is not defined
                at <anonymous>:1:1
            """;

        var result = ErrorParser.Parse(input);

        Assert.Equal(ErrorLanguage.JavaScript, result.Language);
        Assert.Equal("ReferenceError", result.ErrorType);
        Assert.Equal("foo is not defined", result.Message);
    }

    // ---- PowerShell ------------------------------------------------------------------

    [Fact]
    public void Parse_PowerShell_CommandError()
    {
        const string input = """
            Get-Item : Cannot find path 'C:\nope' because it does not exist.
            At line:1 char:1
            + Get-Item C:\nope
            + ~~~~~~~~~~~~~~~~
                + CategoryInfo          : ObjectNotFound: (C:\nope:String) [Get-Item], ItemNotFoundException
                + FullyQualifiedErrorId : System.IO.FileNotFoundException,Microsoft.PowerShell.Commands.GetItemCommand
            """;

        var result = ErrorParser.Parse(input);

        Assert.Equal(ErrorLanguage.PowerShell, result.Language);
        Assert.Equal("System.IO.FileNotFoundException", result.ErrorType);
        // Verbatim string: the input is a raw string, so the path keeps its literal backslash.
        Assert.Equal(@"Cannot find path 'C:\nope' because it does not exist.", result.Message);
        Assert.Equal(1, result.LineNumber);
        Assert.Null(result.FilePath);
        Assert.True(result.HasStructure);
    }

    // ---- Generic ---------------------------------------------------------------------

    [Fact]
    public void Parse_PlainText_IsGeneric()
    {
        const string input = "Something went wrong in the widget";

        var result = ErrorParser.Parse(input);

        Assert.Equal(ErrorLanguage.Generic, result.Language);
        Assert.Equal("Something went wrong in the widget", result.Message);
        Assert.Null(result.ErrorType);
        Assert.False(result.HasStructure);
    }

    [Fact]
    public void Parse_MultiLineGeneric_UsesFirstLineAsMessage()
    {
        const string input = """
            Build failed
            extra detail line
            """;

        var result = ErrorParser.Parse(input);

        Assert.Equal(ErrorLanguage.Generic, result.Language);
        Assert.Equal("Build failed", result.Message);
    }

    // ---- Never throws ----------------------------------------------------------------

    [Theory]
    [InlineData("at ")]
    [InlineData("Error:")]
    [InlineData("File \"\", line ")]
    [InlineData("{{{ weird ]]{ syntax")]
    [InlineData("a\nb\nc")]
    public void Parse_MalformedInput_DoesNotThrow(string input)
    {
        var ex = Record.Exception(() => ErrorParser.Parse(input));
        Assert.Null(ex);
    }
}