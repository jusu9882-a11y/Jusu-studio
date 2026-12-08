using System.Globalization;

namespace JUSU.Studio.Slicer.Slicing;

public sealed record GCodeAnalysisIssue(int LineNumber, string Code, string Message);

public sealed record GCodeAnalysisReport(
    int CommandCount,
    int MovementCount,
    int ExtrusionMoveCount,
    IReadOnlyList<GCodeAnalysisIssue> Issues)
{
    public bool IsValid => Issues.Count == 0;
}

/// <summary>
/// Performs a syntax and numeric-safety pass over the G-code dialect emitted by JUSU Studio.
/// This is a lightweight validator, not a printer-firmware simulator.
/// </summary>
public static class GCodeAnalyzer
{
    public static GCodeAnalysisReport Analyze(string gcode)
    {
        ArgumentNullException.ThrowIfNull(gcode);

        var issues = new List<GCodeAnalysisIssue>();
        var commandCount = 0;
        var movementCount = 0;
        var extrusionMoveCount = 0;
        using var reader = new StringReader(gcode);
        var lineNumber = 0;

        while (reader.ReadLine() is { } rawLine)
        {
            lineNumber++;
            var commentStart = rawLine.IndexOf(';');
            var line = (commentStart >= 0 ? rawLine[..commentStart] : rawLine).Trim();
            if (line.Length == 0) continue;

            var words = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (words.Length == 0) continue;

            if (!TryReadWord(words[0], out var commandLetter, out var commandValue) ||
                !double.IsFinite(commandValue) || commandLetter is not ('G' or 'M' or 'T'))
            {
                issues.Add(new GCodeAnalysisIssue(lineNumber, "invalid-command",
                    "The first word must be a G, M, or T command with a numeric code."));
                continue;
            }

            commandCount++;
            var hasAxis = false;
            var hasExtrusion = false;
            var lineInvalid = false;

            for (var i = 1; i < words.Length; i++)
            {
                if (!TryReadWord(words[i], out var letter, out var value))
                {
                    issues.Add(new GCodeAnalysisIssue(lineNumber, "invalid-word",
                        $"'{words[i]}' is not a letter followed by a valid number."));
                    lineInvalid = true;
                    continue;
                }

                if (!double.IsFinite(value))
                {
                    issues.Add(new GCodeAnalysisIssue(lineNumber, "non-finite-value",
                        $"'{words[i]}' contains a non-finite numeric value."));
                    lineInvalid = true;
                    continue;
                }

                if (letter is 'X' or 'Y' or 'Z') hasAxis = true;
                if (letter == 'E') hasExtrusion = true;
                if (letter == 'F' && value <= 0)
                {
                    issues.Add(new GCodeAnalysisIssue(lineNumber, "invalid-feedrate",
                        "Feedrate values must be greater than zero."));
                    lineInvalid = true;
                }
            }

            if (!lineInvalid && commandLetter == 'G' && (commandValue == 0 || commandValue == 1))
            {
                movementCount++;
                if (hasAxis && hasExtrusion) extrusionMoveCount++;
            }
        }

        return new GCodeAnalysisReport(commandCount, movementCount, extrusionMoveCount, issues);
    }

    private static bool TryReadWord(string word, out char letter, out double value)
    {
        letter = '\0';
        value = 0;
        if (word.Length < 2 || !char.IsAsciiLetter(word[0])) return false;

        letter = char.ToUpperInvariant(word[0]);
        return double.TryParse(word.AsSpan(1), NumberStyles.Float,
            CultureInfo.InvariantCulture, out value);
    }
}
