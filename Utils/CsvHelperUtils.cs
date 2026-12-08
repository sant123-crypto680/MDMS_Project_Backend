using System.Text;

namespace MDMS_PRoject_Backend.Utils;

/// <summary>
/// Pure RFC-4180 CSV parsing and formula-injection-safe CSV formatting helpers.
/// </summary>
public static class CsvHelperUtils
{
    /// <summary>
    /// Neutralizes Excel CSV formula injection (=, +, -, @, \t, \r) and escapes quotes.
    /// </summary>
    public static string SafeCsv(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "\"\"";
        var clean = value.Replace("\"", "\"\"");
        if (clean.StartsWith('=') || clean.StartsWith('+') || clean.StartsWith('-') ||
            clean.StartsWith('@') || clean.StartsWith('\t') || clean.StartsWith('\r'))
        {
            clean = "'" + clean;
        }
        return $"\"{clean}\"";
    }

    public static List<string> ParseCsvLine(string line)
    {
        var result = new List<string>();
        var current = new StringBuilder();
        bool inQuotes = false;

        for (int i = 0; i < line.Length; i++)
        {
            char c = line[i];
            if (inQuotes)
            {
                if (c == '"' && i + 1 < line.Length && line[i + 1] == '"')
                {
                    current.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    inQuotes = false;
                }
                else
                {
                    current.Append(c);
                }
            }
            else
            {
                if (c == '"')
                {
                    inQuotes = true;
                }
                else if (c == ',')
                {
                    result.Add(current.ToString().Trim());
                    current.Clear();
                }
                else
                {
                    current.Append(c);
                }
            }
        }

        result.Add(current.ToString().Trim());
        return result;
    }
}
