using System.Text;
using TrainArena.Data;

namespace TrainArena.Import;

/// <summary>One CSV record; <paramref name="Line"/> is the 1-based line in the file where it starts.</summary>
internal sealed record CsvRow(int Line, IReadOnlyList<string> Cells, bool UnclosedQuote);

/// <summary>
/// CSV records as in RFC 4180: quoted cells may contain delimiters, doubled quotes and line breaks.
/// A quote only opens a quoted cell at its start, so a stray one (24" Monitor) stays plain text.
/// </summary>
internal static class CsvReader
{
    public static IReadOnlyList<CsvRow> Read(string csv, char delimiter)
    {
        ArgumentNullException.ThrowIfNull(csv);
        var text = csv.Replace("\r\n", "\n").Replace('\r', '\n');
        var rows = new List<CsvRow>();
        var position = 0;
        var line = 1;
        while (position < text.Length)
        {
            var (cells, end, closed) = ReadRecord(text, position, delimiter);
            if (!closed)
            {
                // Give up on this line only; otherwise one missing quote would swallow the rest of the file.
                end = text.IndexOf('\n', position);
                end = end < 0 ? text.Length : end;
            }

            rows.Add(new CsvRow(line, cells, !closed));
            line += text.AsSpan(position, end - position).Count('\n') + 1;
            position = end + 1;
        }

        // Excel writes the delimiter as a hint in the first line ("sep=;").
        if (rows.Count > 0 && rows[0].Cells[0].StartsWith("sep=", StringComparison.OrdinalIgnoreCase))
        {
            rows.RemoveAt(0);
        }

        return rows;
    }

    /// <summary>Reads one record; <c>End</c> is the index of its line break (or the text length).</summary>
    private static (List<string> Cells, int End, bool Closed) ReadRecord(string text, int start, char delimiter)
    {
        var cells = new List<string>();
        var cell = new StringBuilder();
        var inQuotes = false;
        var wasQuoted = false;
        var i = start;
        for (; i < text.Length; i++)
        {
            var ch = text[i];
            if (inQuotes)
            {
                if (ch != '"')
                {
                    cell.Append(ch);
                }
                else if (i + 1 < text.Length && text[i + 1] == '"')
                {
                    cell.Append('"');
                    i++;
                }
                else if (cell.ToString().Contains('\n') && !EndsCell(text, i + 1, delimiter))
                {
                    // The quote belongs to a later line, so the opening one was never closed.
                    return (cells, i, false);
                }
                else
                {
                    inQuotes = false;
                }
            }
            else if (ch == '\n')
            {
                break;
            }
            else if (ch == delimiter)
            {
                cells.Add(cell.ToString());
                cell.Clear();
                wasQuoted = false;
            }
            else if (ch == '"' && !wasQuoted && string.IsNullOrWhiteSpace(cell.ToString()))
            {
                cell.Clear();
                inQuotes = true;
                wasQuoted = true;
            }
            else
            {
                cell.Append(ch);
            }
        }

        cells.Add(cell.ToString());
        return (cells, i, !inQuotes);
    }

    /// <summary>After a closing quote only spaces may follow before the delimiter or line break.</summary>
    private static bool EndsCell(string text, int index, char delimiter)
    {
        while (index < text.Length && text[index] == ' ')
        {
            index++;
        }

        return index >= text.Length || text[index] == delimiter || text[index] == '\n';
    }
}
