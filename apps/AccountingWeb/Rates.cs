using System.Text;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Qadiff.Accounting;

internal sealed record RateCalculationRequest(IReadOnlyList<string> Amounts, string Percentage);
internal sealed record RateExerciseSubmission(
    string Answer, [property: JsonNumberHandling(JsonNumberHandling.Strict)] int Revision);
internal sealed record RateExercise(string Id, string Title, string Prompt, IReadOnlyList<string> Amounts, string Percentage);
internal sealed record RateStep(RateInput Input, RateResult Result);
internal sealed record RateTotal(string Amount, int Scale);
internal sealed record RateCalculationResult(
    RoundingSettings Settings, IReadOnlyList<RateStep> Steps, RateTotal Result,
    IReadOnlyList<string> Amounts, string Percentage, bool? Correct);

internal static class Rates
{
    public static IReadOnlyList<RateExercise> Exercises { get; } =
    [
        new("card-fee", "カード決済の手数料", "12,320円の売上に2.12345％の手数料がかかります。手数料は何円ですか。", ["12320"], "2.12345"),
        new("negative-adjustment", "手数料の取消し", "−123.4565円の調整額に10％を適用します。符号も含めた手数料の調整額は何円ですか。", ["-123.4565"], "10"),
        new("two-lines", "2明細の手数料", "123円の明細が2件あり、手数料率は10％です。現在の設定で手数料の合計は何円ですか。", ["123", "123"], "10"),
        new("single-round", "小数のある取引", "124.9995円に10％を適用します。現在の設定で手数料は何円ですか。", ["124.9995"], "10")
    ];

    /// <summary>Parses and validates the request; no amount is calculated here.</summary>
    public static RatePlan Prepare(RateCalculationRequest request)
    {
        if (request.Amounts.Count is < 1 or > 20)
            throw new DraftInputException("INVALID_AMOUNTS", "金額は 1 件から 20 件まで入力してください。");
        if (!RateDecimal.TryParse(request.Percentage, out var percentage))
            throw new DraftInputException("INVALID_PERCENTAGE", "料率は小数点以下 18 桁以内の数値で入力してください。");

        var amounts = new RateDecimal[request.Amounts.Count];
        for (var index = 0; index < amounts.Length; index++)
        {
            if (!RateDecimal.TryParse(request.Amounts[index], out amounts[index]))
                throw new DraftInputException("INVALID_AMOUNT", $"{index + 1} 件目の金額を小数点以下 18 桁以内の数値で入力してください。");
        }

        return new(amounts, percentage);
    }

    // The total basis sums the source amounts in Core: each is multiplied by a power of ten (written as text)
    // to the largest scale, so the sum is an exact integer count of minor units at that scale.
    private static async Task<RateInput[]> BuildInputsAsync(
        AccountingCoreClient core, RatePlan plan, RoundingSettings settings, CancellationToken ct)
    {
        var amounts = plan.Amounts;
        if (settings.Basis == "total" && amounts.Length > 1)
        {
            var scale = amounts.Max(amount => amount.Scale);
            var tokens = new List<string>();
            for (var index = 0; index < amounts.Length; index++)
            {
                tokens.AddRange([amounts[index].MinorUnits, RateDecimal.PowerOfTen(scale - amounts[index].Scale), "*"]);
                if (index > 0)
                    tokens.Add("+");
            }

            var total = (await core.CalculateExpressionsAsync([new ExpressionRequest("total", tokens)], null, ct)).Single();
            if (total.Id != "total" || total.Denominator != "1" || !RateDecimal.IsCanonicalInteger(total.Numerator))
                throw new InvalidDataException("Core returned an invalid source total.");
            amounts = [new RateDecimal(total.Numerator, scale)];
        }

        var numerator = plan.Percentage.MinorUnits;
        var denominator = RateDecimal.PowerOfTen(plan.Percentage.Scale + 2);
        var rounding = new RoundingRule(settings.Mode, settings.Scale);
        return amounts.Select(amount => new RateInput(amount.MinorUnits, amount.Scale, numerator, denominator, rounding)).ToArray();
    }

    public static async Task<RateCalculationResult> CalculateAsync(
        AccountingCoreClient core, RateCalculationRequest request, RatePlan plan,
        RoundingSettings settings, RateDecimal? answer, CancellationToken ct)
    {
        var inputs = await BuildInputsAsync(core, plan, settings, ct);
        var steps = new List<RateStep>(inputs.Length);
        foreach (var input in inputs)
        {
            var result = await core.CalculateRateAsync(input, ct);
            if (result.Scale != settings.Scale || !RateDecimal.IsCanonicalInteger(result.Amount))
                throw new InvalidDataException("Core returned an invalid rounded rate amount.");
            steps.Add(new RateStep(input, result));
        }

        // The total of the rounded line amounts is Core's sum; a single amount is its own total.
        var total = steps[0].Result.Amount;
        if (steps.Count > 1)
        {
            var expression = new List<string> { total };
            foreach (var step in steps.Skip(1))
                expression.AddRange([step.Result.Amount, "+"]);
            var sum = (await core.CalculateExpressionsAsync([new ExpressionRequest("total", expression)], null, ct)).Single();
            if (sum.Id != "total" || sum.Denominator != "1" || !RateDecimal.IsCanonicalInteger(sum.Numerator))
                throw new InvalidDataException("Core returned an invalid rounded total.");
            total = sum.Numerator;
        }

        // Grading compares normalized decimal text, so no amount is scaled or subtracted here.
        bool? correct = answer is { } submitted
            ? new RateDecimal(total, settings.Scale).Normalized() == submitted.Normalized()
            : null;
        return new RateCalculationResult(settings, steps, new RateTotal(total, settings.Scale),
            request.Amounts, request.Percentage, correct);
    }
}

internal sealed record RatePlan(RateDecimal[] Amounts, RateDecimal Percentage);

/// <summary>A decimal as canonical integer text of minor units and a scale. Only Core calculates with it.</summary>
internal readonly partial record struct RateDecimal(string MinorUnits, int Scale)
{
    public const int MaxScale = 18;

    [GeneratedRegex(@"\A(?<sign>[+-]?)(?<whole>[0-9]+|[0-9]{1,3}(?:,[0-9]{3})+)?(?:\.(?<fraction>[0-9]+))?\z",
        RegexOptions.CultureInvariant)]
    private static partial Regex DecimalPattern();

    public static bool TryParse(string? value, out RateDecimal number)
    {
        const int maxLength = 128;
        number = default;
        if (value is not { Length: > 0 and <= maxLength })
            return false;

        string text;
        try
        {
            text = value.Normalize(NormalizationForm.FormKC).Trim().Replace('−', '-');
        }
        catch (ArgumentException)
        {
            return false;
        }
        if (text.Length > maxLength)
            return false;

        var match = DecimalPattern().Match(text);
        var whole = match.Groups["whole"].Value;
        var fraction = match.Groups["fraction"].Value;
        if (!match.Success || (whole.Length == 0 && fraction.Length == 0) || fraction.Length > MaxScale)
            return false;

        var digits = (whole.Replace(",", "") + fraction).TrimStart('0');
        var minor = digits.Length == 0 ? "0" : match.Groups["sign"].Value == "-" ? "-" + digits : digits;
        number = new RateDecimal(minor, fraction.Length);
        return true;
    }

    public bool IsNegative => MinorUnits[0] == '-';

    /// <summary>
    /// The rate is between 0 and 100 percent, read as the shape of its canonical text: a whole part of at most two
    /// digits, or exactly 100. No numeric comparison is made.
    /// </summary>
    public bool IsPercentage => PercentageText().IsMatch(Normalized());

    public static string PowerOfTen(int exponent) => "1" + new string('0', exponent);

    public static bool IsCanonicalInteger(string? text) => text is { Length: > 0 } && CanonicalInteger().IsMatch(text);

    /// <summary>Decimal text without trailing fractional zeros, so equal values have equal text.</summary>
    public string Normalized()
    {
        var negative = IsNegative;
        var digits = negative ? MinorUnits[1..] : MinorUnits;
        digits = digits.PadLeft(Scale + 1, '0');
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
