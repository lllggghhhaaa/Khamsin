using System.Globalization;

namespace Khamsin;

/// <summary>
/// The numeric spacing scale. Values are multipliers of <c>--spacing</c>; <c>px</c> is the single
/// physical-pixel exception.
/// </summary>
public static class SpacingScale
{
    private static readonly Dictionary<string, string> Multipliers = new(StringComparer.Ordinal)
    {
        ["0"] = "0",
        ["0.5"] = "0.5",
        ["1"] = "1",
        ["1.5"] = "1.5",
        ["2"] = "2",
        ["2.5"] = "2.5",
        ["3"] = "3",
        ["3.5"] = "3.5",
        ["4"] = "4",
        ["5"] = "5",
        ["6"] = "6",
        ["7"] = "7",
        ["8"] = "8",
        ["9"] = "9",
        ["10"] = "10",
        ["11"] = "11",
        ["12"] = "12",
        ["14"] = "14",
        ["16"] = "16",
        ["20"] = "20",
        ["24"] = "24",
        ["28"] = "28",
        ["32"] = "32",
        ["36"] = "36",
        ["40"] = "40",
        ["44"] = "44",
        ["48"] = "48",
        ["52"] = "52",
        ["56"] = "56",
        ["60"] = "60",
        ["64"] = "64",
        ["72"] = "72",
        ["80"] = "80",
        ["96"] = "96",
    };

    public static bool IsKnown(string key) => key == "px" || Multipliers.ContainsKey(key) || TryParseDynamic(key, out _);

    /// <summary>Scale keys available to utilities that re-use the numeric steps.</summary>
    internal static IEnumerable<string> Steps => Multipliers.Keys;

    /// <summary>
    /// Formats the spacing expression for a scale key, negating when requested. Beyond the curated
    /// map any canonical non-negative number is accepted (Tailwind v4's dynamic spacing): utilities
    /// such as <c>w-42</c> or <c>w-4.5</c> compute <c>calc(var(--spacing) * …)</c> on demand.
    /// </summary>
    public static bool TryFormat(string key, bool negative, out string value)
    {
        if (key == "px")
        {
            value = negative ? "-1px" : "1px";
            return true;
        }

        if (Multipliers.TryGetValue(key, out var multiplier))
        {
            if (multiplier == "0")
            {
                value = "0";
                return true;
            }

            value = $"calc(var(--spacing) * {(negative ? "-" : string.Empty)}{multiplier})";
            return true;
        }

        if (TryParseDynamic(key, out var number))
        {
            value = number == 0 ? 
                "0" : 
                $"calc(var(--spacing) * {(negative ? "-" : string.Empty)}{FormatNumber(number)})";
            return true;
        }

        value = string.Empty;
        return false;
    }

    /// <summary>
    /// Canonical non-negative numbers only: no sign, exponent, leading zeros or trailing dot —
    /// <c>42</c> and <c>4.5</c> parse, <c>07</c>, <c>1e3</c> and <c>.5</c> do not.
    /// </summary>
    private static bool TryParseDynamic(string key, out double number)
    {
        number = 0;
        if (key.Length is 0 or > 12)
            return false;

        var dot = key.IndexOf('.');
        if (dot >= 0 && (dot == 0 || dot == key.Length - 1 || key.IndexOf('.', dot + 1) >= 0))
            return false;

        foreach (var c in key)
        {
            if (c is >= '0' and <= '9' or '.')
                continue;

            return false;
        }

        if (key[0] == '0' && key.Length > 1 && key[1] != '.')
            return false;

        return double.TryParse(key, NumberStyles.Float, CultureInfo.InvariantCulture, out number);
    }

    /// <summary>Formats a fraction such as <c>1/3</c> as a percentage, or fails when malformed.</summary>
    public static bool TryFormatFraction(string key, bool negative, out string value)
    {
        value = string.Empty;
        var slash = key.IndexOf('/');
        if (slash <= 0 || slash == key.Length - 1)
            return false;

        if (!int.TryParse(key.Substring(0, slash), NumberStyles.None, CultureInfo.InvariantCulture, out var numerator) ||
            !int.TryParse(key.Substring(slash + 1), NumberStyles.None, CultureInfo.InvariantCulture, out var denominator))
            return false;

        if (numerator <= 0 || denominator is < 2 or > 12 || numerator >= denominator)
            return false;

        var percentage = numerator * 100d / denominator;
        value = $"{(negative ? "-" : string.Empty)}{FormatNumber(percentage)}%";
        return true;
    }

    internal static string FormatNumber(double number)
    {
        var rounded = Math.Round(number, 6, MidpointRounding.AwayFromZero);
        var text = rounded.ToString("0.######", CultureInfo.InvariantCulture);
        return text;
    }
}
