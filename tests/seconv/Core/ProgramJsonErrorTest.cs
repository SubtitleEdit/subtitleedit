using System.Text.Json;
using Xunit;

namespace SeConvTests.Core;

public class ProgramJsonErrorTest
{
    [Theory]
    [InlineData("info", "Usage: seconv info")]
    [InlineData("info missing.srt", "Subtitle file not found")]
    [InlineData("lint", "Usage: seconv lint")]
    [InlineData("lint missing-directory/*.srt", "No files matched")]
    [InlineData("optimize-nocr", "Usage: seconv optimize-nocr")]
    [InlineData("optimize-nocr missing.nocr", "nOCR database not found")]
    [InlineData("optimize-nocr missing.nocr --output", "requires a path")]
    [InlineData("optimize-nocr missing.nocr --output:", "requires a path")]
    [InlineData("optimize-nocr missing.nocr --outpt:copy.nocr", "Unknown option")]
    [InlineData("optimize-nocr missing.nocr --output /output:copy.nocr", "requires a path")]
    [InlineData("optimize-nocr missing.nocr --output /outputs/copy.nocr", "nOCR database not found")]
    public void Failure_WritesOneErrorDocumentToStdout(string command, string expected)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var originalOut = Console.Out;
        var originalError = Console.Error;
        int exitCode;
        try
        {
            Console.SetOut(stdout);
            Console.SetError(stderr);
            exitCode = SeConv.Program.Run([.. command.Split(' '), "--json"]);
        }
        finally
        {
            Console.SetOut(originalOut);
            Console.SetError(originalError);
        }

        Assert.Equal(1, exitCode);
        Assert.Empty(stderr.ToString());
        using var document = JsonDocument.Parse(stdout.ToString());
        var result = document.RootElement;
        Assert.False(result.GetProperty("success").GetBoolean());
        var error = Assert.Single(result.GetProperty("errors").EnumerateArray());
        Assert.Contains(expected, error.GetString());
    }
}
