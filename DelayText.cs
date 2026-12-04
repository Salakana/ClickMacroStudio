using System.Globalization;
using System.Text.RegularExpressions;

namespace ClickMacroStudio;

static class DelayText
{
    static readonly Regex Part = new(@"\G\s*([0-9]+(?:[.,][0-9]+)?)\s*(ms|s|m|h|d)",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public const string InputHint = "Enter a delay such as 250ms, 2.5s, 1m 30s, 1h or 1d. A bare number means milliseconds.";

    public static bool TryParse(string? text, out int milliseconds)
    {
        text = text?.Trim() ?? "";
        if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out milliseconds))
            return true;

        milliseconds = 0;
        decimal total = 0;
        int position = 0;
        foreach (Match match in Part.Matches(text))
        {
            if (!decimal.TryParse(match.Groups[1].Value.Replace(',', '.'), NumberStyles.AllowDecimalPoint,
                    CultureInfo.InvariantCulture, out decimal amount))
                return false;
            int scale = match.Groups[2].Value.ToLowerInvariant() switch
            {
                "d" => 86400000, "h" => 3600000, "m" => 60000, "s" => 1000, _ => 1
            };
            if (amount > int.MaxValue || (total += amount * scale) > int.MaxValue)
                return false;
            position = match.Index + match.Length;
        }
        if (position == 0 || position != text.Length || total != decimal.Truncate(total))
            return false;
        milliseconds = (int)total;
        return true;
    }

    public static string Format(int milliseconds)
    {
        if (milliseconds < 1000) return $"{milliseconds} ms";
        TimeSpan duration = TimeSpan.FromMilliseconds(milliseconds);
        var parts = new List<string>(4);
        if (duration.Days > 0) parts.Add($"{duration.Days} d");
        if (duration.Hours > 0) parts.Add($"{duration.Hours} h");
        if (duration.Minutes > 0) parts.Add($"{duration.Minutes} m");
        decimal seconds = duration.Seconds + duration.Milliseconds / 1000m;
        if (seconds > 0) parts.Add($"{seconds.ToString("0.###", CultureInfo.InvariantCulture)} s");
        return string.Join(" ", parts);
    }
}
