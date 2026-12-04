using System.Globalization;

namespace Traxxer2.Core.Export;

/// <summary>
/// Wraps text into lines that each fit within a maximum width, breaking on whitespace when possible and falling back
/// to breaking an overlong word by grapheme cluster so no line overflows.
/// </summary>
public static class TextWrapper
{
    /// <summary>
    /// Splits <paramref name="text"/> into lines whose measured width is at most <paramref name="maxWidth"/> (except
    /// when a single grapheme is itself wider than <paramref name="maxWidth"/>, in which case it gets its own line).
    /// </summary>
    public static IReadOnlyList<string> Wrap(string text, float maxWidth, Func<string, float> measureWidth)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(measureWidth);
        if (float.IsNaN(maxWidth) || maxWidth <= 0)
            throw new ArgumentOutOfRangeException(nameof(maxWidth), maxWidth, "Maximum width must be positive.");

        if (string.IsNullOrWhiteSpace(text))
            return [];

        if (!text.AsSpan().ContainsAny('\r', '\n'))
        {
            var trimmed = text.Trim();
            if (measureWidth(trimmed) <= maxWidth)
                return [trimmed];

            var singleLines = new List<string>();
            WrapParagraph(trimmed, maxWidth, measureWidth, singleLines);
            return singleLines;
        }

        var lines = new List<string>();
        foreach (var paragraph in text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n'))
        {
            var trimmed = paragraph.Trim();
            if (trimmed.Length == 0)
                continue;

            if (measureWidth(trimmed) <= maxWidth)
            {
                lines.Add(trimmed);
                continue;
            }

            WrapParagraph(trimmed, maxWidth, measureWidth, lines);
        }

        return lines;
    }

    static void WrapParagraph(string paragraph, float maxWidth, Func<string, float> measureWidth, List<string> lines)
    {
        var words = paragraph.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var current = "";

        foreach (var word in words)
        {
            if (current.Length == 0)
            {
                current = AppendWordToEmptyLine(word, maxWidth, measureWidth, lines);
                continue;
            }

            var candidate = $"{current} {word}";
            if (measureWidth(candidate) <= maxWidth)
            {
                current = candidate;
            }
            else
            {
                lines.Add(current);
                current = AppendWordToEmptyLine(word, maxWidth, measureWidth, lines);
            }
        }

        if (current.Length > 0)
            lines.Add(current);
    }

    static string AppendWordToEmptyLine(string word, float maxWidth, Func<string, float> measureWidth, List<string> lines)
    {
        if (measureWidth(word) <= maxWidth)
            return word;

        var chunks = BreakLongWord(word, maxWidth, measureWidth);
        for (var i = 0; i < chunks.Count - 1; i++)
            lines.Add(chunks[i]);

        return chunks[^1];
    }

    static List<string> BreakLongWord(string word, float maxWidth, Func<string, float> measureWidth)
    {
        // Track UTF-16 offsets of each grapheme cluster so we never split inside a surrogate pair or combining sequence.
        var offsets = new List<int>();
        var enumerator = StringInfo.GetTextElementEnumerator(word);
        while (enumerator.MoveNext())
            offsets.Add(enumerator.ElementIndex);
        offsets.Add(word.Length);

        var elementCount = offsets.Count - 1;
        var chunks = new List<string>();
        var start = 0;

        while (start < elementCount)
        {
            var low = 1;
            var high = elementCount - start;
            var best = 1;

            while (low <= high)
            {
                var mid = low + (high - low) / 2;
                var slice = word[offsets[start]..offsets[start + mid]];
                if (measureWidth(slice) <= maxWidth)
                {
                    best = mid;
                    low = mid + 1;
                }
                else
                {
                    high = mid - 1;
                }
            }

            chunks.Add(word[offsets[start]..offsets[start + best]]);
            start += best;
        }

        return chunks;
    }
}
