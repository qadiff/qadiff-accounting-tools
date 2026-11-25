using System.Text.Json.Serialization;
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

    /// <summary>Reads the request in the given number culture; no amount is calculated here.</summary>
    public static RatePlan Prepare(RateCalculationRequest request, NumberCulture culture)
    {
        if (request.Amounts.Count is < 1 or > 20)
            throw new DraftInputException("INVALID_AMOUNTS", "金額は 1 件から 20 件まで入力してください。");
        if (!culture.TryRead(request.Percentage, out var percentage))
            throw new DraftInputException("INVALID_PERCENTAGE", "料率は小数点以下 18 桁以内の数値で入力してください。");

        var amounts = new DecimalText[request.Amounts.Count];
        for (var index = 0; index < amounts.Length; index++)
        {
            if (!culture.TryRead(request.Amounts[index], out amounts[index]))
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
                tokens.AddRange([amounts[index].MinorUnits, DecimalText.PowerOfTen(scale - amounts[index].Scale), "*"]);
                if (index > 0)
                    tokens.Add("+");
            }

            var total = (await core.CalculateExpressionsAsync([new ExpressionRequest("total", tokens)], null, ct)).Single();
            if (total.Id != "total" || total.Denominator != "1" || !DecimalText.IsCanonicalInteger(total.Numerator))
                throw new InvalidDataException("Core returned an invalid source total.");
            amounts = [new DecimalText(total.Numerator, scale)];
        }

        var numerator = plan.Percentage.MinorUnits;
        var denominator = DecimalText.PowerOfTen(plan.Percentage.Scale + 2);
        var rounding = new RoundingRule(settings.Mode, settings.Scale);
        return amounts.Select(amount => new RateInput(amount.MinorUnits, amount.Scale, numerator, denominator, rounding)).ToArray();
    }

    /// <summary>Calculates the plan; the result records the inputs as canonical decimal text.</summary>
    public static async Task<RateCalculationResult> CalculateAsync(
        AccountingCoreClient core, RatePlan plan, RoundingSettings settings, DecimalText? answer, CancellationToken ct)
    {
        var inputs = await BuildInputsAsync(core, plan, settings, ct);
        var steps = new List<RateStep>(inputs.Length);
        foreach (var input in inputs)
        {
            var result = await core.CalculateRateAsync(input, ct);
            if (result.Scale != settings.Scale || !DecimalText.IsCanonicalInteger(result.Amount))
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
            if (sum.Id != "total" || sum.Denominator != "1" || !DecimalText.IsCanonicalInteger(sum.Numerator))
                throw new InvalidDataException("Core returned an invalid rounded total.");
            total = sum.Numerator;
        }

        // Grading compares normalized decimal text, so no amount is scaled or subtracted here.
        bool? correct = answer is { } submitted
            ? new DecimalText(total, settings.Scale).Normalized() == submitted.Normalized()
            : null;
        return new RateCalculationResult(settings, steps, new RateTotal(total, settings.Scale),
            plan.Amounts.Select(amount => amount.Normalized()).ToArray(), plan.Percentage.Normalized(), correct);
    }
}

internal sealed record RatePlan(DecimalText[] Amounts, DecimalText Percentage);
