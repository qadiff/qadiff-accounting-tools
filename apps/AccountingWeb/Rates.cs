using System.Globalization;
using System.Numerics;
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

    public static RateInput[] Prepare(RateCalculationRequest request, RoundingSettings settings)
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

        var numerator = RateDecimal.FormatInteger(percentage.MinorUnits);
        var denominator = RateDecimal.FormatInteger(BigInteger.Pow(10, percentage.Scale + 2));
        var rounding = new RoundingRule(settings.Mode, settings.Scale);
        if (settings.Basis == "total")
        {
            var scale = amounts.Max(amount => amount.Scale);
            var total = amounts.Aggregate(BigInteger.Zero, (sum, amount) => sum + amount.AtScale(scale));
            amounts = [new RateDecimal(total, scale)];
        }

        return amounts.Select(amount => new RateInput(
            RateDecimal.FormatInteger(amount.MinorUnits), amount.Scale, numerator, denominator, rounding)).ToArray();
    }

    public static async Task<RateCalculationResult> CalculateAsync(
        AccountingCoreClient core, RateCalculationRequest request, RateInput[] inputs,
        RoundingSettings settings, RateDecimal? answer, CancellationToken ct)
    {
        var steps = new List<RateStep>(inputs.Length);
        var total = BigInteger.Zero;
        foreach (var input in inputs)
        {
            var result = await core.CalculateRateAsync(input, ct);
            if (result.Scale != settings.Scale || !BigInteger.TryParse(result.Amount,
                NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var amount) ||
                RateDecimal.FormatInteger(amount) != result.Amount)
                throw new InvalidDataException("Core returned an invalid rounded rate amount.");
            total += amount;
            steps.Add(new RateStep(input, result));
        }

        bool? correct = null;
        if (answer is { } submitted)
        {
            var scale = Math.Max(settings.Scale, submitted.Scale);
            correct = new RateDecimal(total, settings.Scale).AtScale(scale) == submitted.AtScale(scale);
        }

        return new RateCalculationResult(settings, steps, new RateTotal(RateDecimal.FormatInteger(total), settings.Scale),
            request.Amounts, request.Percentage, correct);
    }
}

internal readonly partial record struct RateDecimal(BigInteger MinorUnits, int Scale)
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

        var digits = match.Groups["sign"].Value + whole.Replace(",", "") + fraction;
        number = new RateDecimal(BigInteger.Parse(digits, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture), fraction.Length);
        return true;
    }

    public static string FormatInteger(BigInteger number) => number.ToString(CultureInfo.InvariantCulture);

    public BigInteger AtScale(int scale) => MinorUnits * BigInteger.Pow(10, scale - Scale);
}
