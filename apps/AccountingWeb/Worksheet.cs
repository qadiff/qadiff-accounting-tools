using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.RateLimiting;
using Qadiff.Accounting;

internal sealed record LessonQuestion(
    string Id, string Prompt, string Explanation, string? Unit = null,
    IReadOnlyList<string>? Formula = null, string? Answer = null, IReadOnlyList<string>? Options = null);
internal sealed record WorksheetSubmission(IReadOnlyDictionary<string, string?> Answers);
internal sealed record QuestionResult(string Id, bool Correct, string Answer, string Explanation);

internal sealed class CoreBusyException : Exception;

/// <summary>
/// Choice questions are graded against their stored answer. Numeric questions name values in `Formula`;
/// Core's calculateExpressions evaluates them over the lesson's example ledger, and this class only compares.
/// </summary>
internal sealed partial class Worksheet
{
    private const int MaxTokens = 256;
    private readonly Lesson lesson;
    private readonly LessonLedger ledger;
    private readonly AccountingCoreClient core;
    private readonly ConcurrencyLimiter capacity;
    private readonly Dictionary<string, LessonQuestion> questions;
    private readonly SingleFlight<string, IReadOnlyDictionary<string, string>> formulaAnswers = new();

    public Worksheet(Lesson lesson, LessonLedger ledger, AccountingCoreClient core, ConcurrencyLimiter capacity)
    {
        this.lesson = lesson;
        this.ledger = ledger;
        this.core = core;
        this.capacity = capacity;
        questions = (lesson.Questions ?? []).ToDictionary(
            question => question.Id, question => Validate(lesson.Id, question), StringComparer.Ordinal);
    }

    public async Task<QuestionResult[]> CheckAsync(IReadOnlyDictionary<string, string?> answers, CancellationToken ct)
    {
        if (answers.Count == 0)
            throw new DraftInputException("MISSING_ANSWERS", "少なくとも1問に回答してください。");
        var submitted = answers.Select(pair =>
        {
            if (!questions.TryGetValue(pair.Key, out var question) ||
                pair.Value is not { Length: > 0 and <= 128 } value || string.IsNullOrWhiteSpace(value))
                throw new DraftInputException("INVALID_ANSWER", "設問と回答の入力を確認してください。");
            return (question, value);
        }).ToArray();
        var expected = submitted.Any(item => item.question.Formula is not null)
            ? await ExpectedFormulaAnswersAsync(ct)
            : null;
        return submitted.Select(item =>
        {
            var (question, value) = item;
            var answer = question.Formula is null ? question.Answer! : expected![question.Id];
            var correct = question.Formula is null
                ? string.Equals(value.Trim(), answer, StringComparison.Ordinal)
                : TryReadInteger(value, out var number) &&
                    number.ToString(CultureInfo.InvariantCulture) == answer;
            return new QuestionResult(question.Id, correct, answer, question.Explanation);
        }).ToArray();
    }

    // One Core call per lesson however many first gradings arrive together; a failure is not cached.
    private Task<IReadOnlyDictionary<string, string>> ExpectedFormulaAnswersAsync(CancellationToken ct) =>
        formulaAnswers.GetAsync(lesson.Id, LoadFormulaAnswersAsync, ct);

    private async Task<IReadOnlyDictionary<string, string>> LoadFormulaAnswersAsync()
    {
        var ct = CancellationToken.None;
        var requests = questions.Values.Where(question => question.Formula is not null)
            .Select(question => new ExpressionRequest(question.Id, question.Formula!)).ToArray();
        var (input, reporting) = ledger.Prepare(lesson.Entries);
        using var lease = await capacity.AcquireAsync(cancellationToken: ct);
        if (!lease.IsAcquired)
            throw new CoreBusyException();
        var values = await CoreRejection.OnLessonData(core.CalculateExpressionsAsync(
            requests, new ExpressionLedger(input, reporting, LessonLedger.Unit), ct));
        if (values.Count != requests.Length || values.Zip(requests).Any(pair => pair.First.Id != pair.Second.Id))
            throw new InvalidDataException($"Core returned unexpected expression values for {lesson.Id}.");
        var answers = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var value in values)
        {
            if (value.Denominator != "1")
                throw new InvalidDataException($"Non-integer answer in {lesson.Id}/{value.Id}.");
            answers[value.Id] = value.Numerator;
        }
        return answers;
    }

    [GeneratedRegex(@"^[+-]?(?:[0-9]+|[0-9]{1,3}(?:,[0-9]{3})+)$", RegexOptions.CultureInvariant)]
    private static partial Regex IntegerAnswer();

    private static bool TryReadInteger(string value, out BigInteger number)
    {
        var text = value.Normalize(NormalizationForm.FormKC).Trim().Replace('−', '-');
        number = default;
        return IntegerAnswer().IsMatch(text) && BigInteger.TryParse(
            text.Replace(",", ""), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number);
    }

    [GeneratedRegex(@"^(?:\+|-|\*|/|0|-?[1-9][0-9]{0,63})$", RegexOptions.CultureInvariant)]
    private static partial Regex SyntaxToken();

    [GeneratedRegex(@"^(?:(?:opening|debit|credit|closing):[^\s:][^\s]*|revenue|expenses|netIncome|assets|liabilities|equity|openingUnclosedIncome|totalEquity|cash|openingCash|operating|investing|financing|netChange)$",
        RegexOptions.CultureInvariant)]
    private static partial Regex ValueName();

    // Checks the shape of the data only. Evaluating a formula, and so its stack and unknown names, is Core's job.
    private static LessonQuestion Validate(string lessonId, LessonQuestion question)
    {
        if (question.Formula is null &&
            question.Answer is { Length: > 0 } answer && question.Options is { Count: >= 2 } options &&
            options.Distinct(StringComparer.Ordinal).Count() == options.Count && options.Contains(answer, StringComparer.Ordinal))
            return question;

        if (question.Formula is { Count: > 0 } formula && formula.Count <= MaxTokens &&
            question.Answer is null && question.Options is null &&
            formula.All(token => token is not null && token.Length <= 128 &&
                (SyntaxToken().IsMatch(token) || ValueName().IsMatch(token))))
            return question;
        throw new InvalidDataException($"Invalid question {lessonId}/{question.Id}.");
    }
}
