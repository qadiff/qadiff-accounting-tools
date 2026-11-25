using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

/// <summary>
/// A decimal as canonical integer text of minor units and a scale, such as ("-123457", 4) for -12.3457. Only Core
/// calculates with it; the host reads, compares and writes it as text.
/// </summary>
internal readonly partial record struct DecimalText(string MinorUnits, int Scale)
{
    public const int MaxScale = 18;

    public bool IsNegative => MinorUnits[0] == '-';

    /// <summary>The number of digits before the decimal point, without leading zeros.</summary>
    public int IntegerDigits => Math.Max(0, MinorUnits.TrimStart('-').Length - Scale);

    /// <summary>
    /// The rate is between 0 and 100 percent, read as the shape of its canonical text: a whole part of at most two
    /// digits, or exactly 100. No numeric comparison is made.
    /// </summary>
    public bool IsPercentage => PercentageText().IsMatch(Normalized());

    public static string PowerOfTen(int exponent) => "1" + new string('0', exponent);

    public static bool IsCanonicalInteger(string? text) => text is { Length: > 0 } && CanonicalInteger().IsMatch(text);

    /// <summary>The minor units at a scale no smaller than this text's own, by appending zeros.</summary>
    public bool TryAtScale(int scale, out string minorUnits)
    {
        minorUnits = Scale > scale ? "" : MinorUnits == "0" ? "0" : MinorUnits + new string('0', scale - Scale);
        return Scale <= scale;
    }

    /// <summary>Decimal text with '.' and without trailing fractional zeros, so equal values have equal text.</summary>
    public string Normalized()
    {
        var negative = IsNegative;
        var digits = (negative ? MinorUnits[1..] : MinorUnits).PadLeft(Scale + 1, '0');
        var whole = digits[..(digits.Length - Scale)];
        var fraction = digits[(digits.Length - Scale)..].TrimEnd('0');
        var text = fraction.Length == 0 ? whole : $"{whole}.{fraction}";
        return negative && text != "0" ? "-" + text : text;
    }

    [GeneratedRegex(@"\A(?:0|-?[1-9][0-9]*)\z", RegexOptions.CultureInvariant)]
    private static partial Regex CanonicalInteger();

    [GeneratedRegex(@"\A(?:[0-9]{1,2}(?:\.[0-9]+)?|100)\z", RegexOptions.CultureInvariant)]
    private static partial Regex PercentageText();
}

/// <summary>
/// How one culture writes numbers, taken from .NET's <see cref="CultureInfo"/>: the decimal and group separators,
/// the group sizes and the signs. Text is read into <see cref="DecimalText"/> by string handling only, so no digit is
/// lost or rounded.
/// </summary>
internal sealed class NumberCulture
{
    private const int MaxLength = 128;

    /// <summary>
    /// For the app's own data, such as lesson rates: '.' as the decimal separator and no digit groups, so text such as
    /// "1,000" is rejected rather than read.
    /// </summary>
    public static NumberCulture Canonical { get; } = new(CanonicalCulture());

    private readonly string decimalSeparator; // As typed text is compared; see Comparable.
    private readonly string groupSeparator;
    private readonly int[] groupSizes;

    public NumberCulture(CultureInfo culture)
    {
        var format = culture.NumberFormat;
        Name = culture.Name;
        DisplayName = culture.NativeName;
        DecimalSeparator = Visible(format.NumberDecimalSeparator);
        GroupSeparator = Visible(format.NumberGroupSeparator);
        NegativeSign = Visible(format.NegativeSign);
        decimalSeparator = Comparable(DecimalSeparator);
        groupSeparator = Comparable(GroupSeparator);
        groupSizes = format.NumberGroupSizes;
        // Only a leading sign is read, the separators are single distinct characters that are not digits or signs,
        // and the groups have one size, or a first size and a repeating one (0 ends the grouping), as the browser
        // places them the same way.
        static bool IsSeparator(string text) =>
            text.Length == 1 && !char.IsAsciiDigit(text[0]) && text[0] is not ('-' or '+');
        if (format.NumberNegativePattern != 1 || Comparable(NegativeSign) != "-" ||
            Comparable(Visible(format.PositiveSign)) != "+" || !IsSeparator(decimalSeparator) ||
            !IsSeparator(groupSeparator) || decimalSeparator == groupSeparator ||
            groupSizes is not ([>= 0 and <= 9] or [>= 1 and <= 9, >= 0 and <= 9]))
            throw new ArgumentException(
                $"The culture '{culture.Name}' writes numbers in a form this host does not read.", nameof(culture));
        Example = Write("-1234567.5");
    }

    public string Name { get; }
    public string DisplayName { get; }
    public string DecimalSeparator { get; }
    public string GroupSeparator { get; }
    public IReadOnlyList<int> GroupSizes => groupSizes;
    public string NegativeSign { get; }

    /// <summary>-1234567.5 written in this culture, for choosing one.</summary>
    public string Example { get; }

    /// <summary>
    /// Reads text such as "-1,234.5" (ja-JP), "1.234,5" (de-DE) or "−1 234,5" (sv-SE): an optional leading '-', '−' or
    /// '+'; digits, either without separators or grouped exactly by the culture's group sizes with a nonzero first
    /// digit; and optionally the decimal separator and 1 to 18 digits (the digits before it may be omitted). White
    /// space around the number is ignored. See <see cref="Comparable"/> for the characters read as others. Anything
    /// else is rejected.
    /// </summary>
    public bool TryRead(string? text, out DecimalText value)
    {
        value = default;
        if (text is not { Length: > 0 and <= MaxLength })
            return false;
        var number = Comparable(text).Trim();
        var negative = number.StartsWith('-');
        if (negative || number.StartsWith('+'))
            number = number[1..];
        var point = number.IndexOf(decimalSeparator, StringComparison.Ordinal);
        var whole = point < 0 ? number : number[..point];
        var fraction = point < 0 ? "" : number[(point + 1)..];
        var digits = whole.Replace(groupSeparator, "", StringComparison.Ordinal);
        // A leading zero group is not grouping: "0.125" in de-DE is not 125.
        var grouped = digits.Length != whole.Length;
        if ((point < 0 ? digits.Length == 0 : fraction.Length is 0 or > DecimalText.MaxScale) ||
            !(digits + fraction).All(char.IsAsciiDigit) ||
            (grouped && (digits.StartsWith('0') || Group(digits, groupSeparator) != whole)))
            return false;
        var minor = (digits + fraction).TrimStart('0');
        value = new(minor.Length == 0 ? "0" : negative ? "-" + minor : minor, fraction.Length);
        return true;
    }

    // The digits with the separator between groups of the culture's sizes, counted from the right. The last size
    // repeats, and a size of 0 leaves the remaining digits in one group.
    private string Group(string digits, string separator)
    {
        var groups = new List<string>();
        var end = digits.Length;
        for (var index = 0; end > 0; index++)
        {
            var size = groupSizes[Math.Min(index, groupSizes.Length - 1)];
            var start = size == 0 ? 0 : Math.Max(0, end - size);
            groups.Insert(0, digits[start..end]);
            end = start;
        }
        return string.Join(separator, groups);
    }

    // Canonical decimal text such as "-1234567.5" written with this culture's sign and separators.
    private string Write(string canonical)
    {
        var parts = canonical.TrimStart('-').Split('.');
        var text = Group(parts[0], GroupSeparator) + (parts.Length > 1 ? DecimalSeparator + parts[1] : "");
        return canonical.StartsWith('-') ? NegativeSign + text : text;
    }

    private static CultureInfo CanonicalCulture()
    {
        var culture = (CultureInfo)CultureInfo.InvariantCulture.Clone();
        culture.NumberFormat.NumberGroupSizes = [0];
        return culture;
    }

    // Format characters such as bidirectional marks are not part of a symbol.
    private static string Visible(string text) =>
        string.Concat(text.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.Format));

    // Typed text and the culture's symbols are compared after this mapping, character by character: full-width ASCII
    // forms become ASCII; the no-break, figure, thin, narrow no-break and ideographic spaces become ' '; '−' becomes
    // '-' and '’' becomes '\''. LRM, the zero-width space and the BOM, which cannot reorder digits shown left to right,
    // are dropped. Every other character stays, so it matches only itself: a superscript or circled digit, RLM, ALM
    // or a bidirectional override is rejected.
    private static string Comparable(string text)
    {
        var builder = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (c is '\u200E' or '\u200B' or '\uFEFF')
                continue;
            builder.Append(c switch
            {
                >= '\uFF01' and <= '\uFF5E' => (char)(c - 0xFEE0),
                '\u00A0' or '\u2007' or '\u2009' or '\u202F' or '\u3000' => ' ',
                '\u2212' => '-',
                '\u2019' => '\'',
                _ => c,
            });
        }
        return builder.ToString();
    }
}

/// <summary>
/// The number cultures a learner can choose, from <c>Accounting:NumberCultures</c>; the first is the default. A page
/// gets its culture from the <c>number-culture</c> cookie when it loads and sends it back in the <c>Number-Culture</c>
/// header, so the host reads a request in the culture the page showed. Messages and lessons stay in Japanese.
/// </summary>
internal sealed class NumberCultures
{
    public const string Cookie = "number-culture";
    public const string Header = "Number-Culture";
    private static readonly string[] Defaults = ["ja-JP", "en-US", "en-IN", "de-DE", "de-CH", "fr-FR", "sv-SE"];
    private readonly Dictionary<string, NumberCulture> byName;

    public NumberCultures(IConfiguration configuration)
    {
        // A list (Accounting:NumberCultures:0, :1, ...) or one comma-separated value.
        var section = configuration.GetSection("Accounting:NumberCultures");
        var children = section.GetChildren().ToArray();
        var names = children.Length > 0 ? children.Select(child => child.Value).ToArray()
            : section.Value?.Split(',', StringSplitOptions.TrimEntries) ?? [];
        try
        {
            All = (names.Length > 0 ? names : Defaults).Select(name => new NumberCulture(string.IsNullOrWhiteSpace(name)
                ? throw new ArgumentException("A culture name is empty.")
                : CultureInfo.GetCultureInfo(name, predefinedOnly: true))).ToArray();
            byName = All.ToDictionary(culture => culture.Name, StringComparer.OrdinalIgnoreCase);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidOperationException("Accounting:NumberCultures must list distinct predefined cultures whose " +
                "numbers this host reads, and .NET must not run with invariant globalization.", exception);
        }
        Default = All[0];
    }

    public IReadOnlyList<NumberCulture> All { get; }
    public NumberCulture Default { get; }

    /// <summary>The culture in the request's header, else the cookie's, else the default.</summary>
    public NumberCulture For(HttpRequest request) =>
        Find(request.Headers[Header]) ?? Find(request.Cookies[Cookie]) ?? Default;

    /// <summary>
    /// The request names, in its header, a culture this host does not offer (for example after a configuration change),
    /// so its numbers must not be read in another culture.
    /// </summary>
    public bool HasUnknownHeader(HttpRequest request) =>
        request.Headers.TryGetValue(Header, out var name) && Find(name) is null;

    /// <summary>The culture of a request with its symbols and the cultures offered, for the browser.</summary>
    public object Describe(HttpRequest request)
    {
        var culture = For(request);
        return new
        {
            culture.Name, culture.DecimalSeparator, culture.GroupSeparator, culture.GroupSizes, culture.NegativeSign,
            Supported = All.Select(item => new { item.Name, item.DisplayName, item.Example })
        };
    }

    private NumberCulture? Find(string? name) =>
        name is { Length: > 0 } && byName.TryGetValue(name, out var culture) ? culture : null;
}
