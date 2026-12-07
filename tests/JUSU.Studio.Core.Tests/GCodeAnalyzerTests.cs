using JUSU.Studio.Slicer.Slicing;
using Xunit;

namespace JUSU.Studio.Core.Tests;

public sealed class GCodeAnalyzerTests
{
    [Fact]
    public void Analyze_ValidGeneratedStyleGCode_ReportsMovesAndExtrusion()
    {
        const string gcode = """
            ; JUSU Studio generated G-code
            G21
            G90
            M82
            G0 X10.000 Y10.000 F9000
            G1 X20.000 Y10.000 E0.12345 F2700
            M104 S0
            """;

        var report = GCodeAnalyzer.Analyze(gcode);

        Assert.True(report.IsValid);
        Assert.Equal(6, report.CommandCount);
        Assert.Equal(2, report.MovementCount);
        Assert.Equal(1, report.ExtrusionMoveCount);
    }

    [Fact]
    public void Analyze_IgnoresBlankLinesAndSemicolonComments()
    {
        var report = GCodeAnalyzer.Analyze("; only a comment\n\n G28 ; home\n");

        Assert.True(report.IsValid);
        Assert.Equal(1, report.CommandCount);
    }

    [Theory]
    [InlineData("G1 Xnot-a-number")]
    [InlineData("G1 X1.0 Y")]
    [InlineData("G1 X1 F0")]
    [InlineData("G1 X1 F-10")]
    [InlineData("not-a-command X1")]
    public void Analyze_ReportsMalformedOrUnsafeWords(string line)
    {
        var report = GCodeAnalyzer.Analyze(line);

        Assert.False(report.IsValid);
        Assert.NotEmpty(report.Issues);
    }

    [Fact]
    public void Analyze_ReportsLineNumbers()
    {
        var report = GCodeAnalyzer.Analyze("; header\nG21\nG1 Xbad\n");

        var issue = Assert.Single(report.Issues);
        Assert.Equal(3, issue.LineNumber);
        Assert.Equal("invalid-word", issue.Code);
    }

    [Fact]
    public void Analyze_RejectsNullInput()
    {
        Assert.Throws<ArgumentNullException>(() => GCodeAnalyzer.Analyze(null!));
    }

    [Fact]
    public async Task Analyze_AcceptsGCodeWrittenByCurrentExporter()
    {
        var scene = new[]
        {
            new JUSU.Studio.Core.Scene.SceneObject(
                "Cube",
                JUSU.Studio.Core.Geometry.PrimitiveFactory.CreateCube())
        };
        var profile = new PrintProfile();
        var slice = SlicerEngine.Slice(scene, profile);
        await using var output = new MemoryStream();

        await GCodeExporter.WriteAsync(output, slice, profile);
        var gcode = System.Text.Encoding.UTF8.GetString(output.ToArray());
        var report = GCodeAnalyzer.Analyze(gcode);

        Assert.True(report.IsValid, string.Join("; ", report.Issues.Select(issue =>
            $"line {issue.LineNumber}: {issue.Message}")));
        Assert.True(report.CommandCount > 0);
        Assert.True(report.MovementCount > 0);
        Assert.True(report.ExtrusionMoveCount > 0);
    }
}
