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
    private const int MaxAnswerLength = 128;
    private readonly Lesson lesson;
    private readonly LessonLedger ledger;
    private readonly AccountingCoreClient core;
    private readonly ConcurrencyLimiter capacity;
    private readonly Dictionary<MessageLanguage, Dictionary<string, LessonQuestion>> questions;
    private readonly SingleFlight<string, IReadOnlyDictionary<string, string>> formulaAnswers = new();

    /// <summary>
    /// The lesson in each message language. The languages differ only in text: a formula is the same in all, and a
    /// result is explained in the learner's language.
    /// </summary>
    public Worksheet(IReadOnlyDictionary<MessageLanguage, Lesson> lessons, LessonLedger ledger, AccountingCoreClient core,
        ConcurrencyLimiter capacity)
    {
        lesson = lessons[MessageLanguage.Japanese];
        this.ledger = ledger;
        this.core = core;
        this.capacity = capacity;
        questions = lessons.ToDictionary(pair => pair.Key, pair => (pair.Value.Questions ?? []).ToDictionary(
            question => question.Id, question => Validate($"{lesson.Id} ({pair.Key.Name})", question), StringComparer.Ordinal));
    }

    /// <summary>
    /// Grades the answers in the learner's language; numeric ones are whole numbers read in the learner's number culture.
    /// </summary>
    public async Task<QuestionResult[]> CheckAsync(IReadOnlyDictionary<string, string?> answers, NumberCulture culture,
        MessageLanguage language, CancellationToken ct)
    {
        if (answers.Count == 0)
            throw new DraftInputException("MISSING_ANSWERS", Messages.MissingAnswers);
        var shown = questions[language];
        var submitted = answers.Select(pair =>
        {
            if (!shown.TryGetValue(pair.Key, out var question) ||
                pair.Value is not { Length: > 0 and <= MaxAnswerLength } value || string.IsNullOrWhiteSpace(value))
                throw new DraftInputException("INVALID_ANSWER", Messages.InvalidAnswers);
            return (question, value);
        }).ToArray();
        var expected = submitted.Any(item => item.question.Formula is not null)
            ? await ExpectedFormulaAnswersAsync(ct)
            : null;
        return submitted.Select(item =>
        {
            var (question, value) = item;
            var answer = question.Formula is null ? question.Answer! : expected![question.Id];
            // A choice answer is accepted in either language: the options are distinct across languages too.
            var correct = question.Formula is null
                ? questions.Values.Any(byId => string.Equals(value.Trim(), byId[question.Id].Answer, StringComparison.Ordinal))
                : culture.TryRead(value, out var number) && number.Scale == 0 && number.MinorUnits == answer;
            return new QuestionResult(question.Id, correct, answer, question.Explanation);
        }).ToArray();
    }

    // One Core call per lesson however many first gradings arrive together; a failure is not cached.
    private Task<IReadOnlyDictionary<string, string>> ExpectedFormulaAnswersAsync(CancellationToken ct) =>
        formulaAnswers.GetAsync(lesson.Id, LoadFormulaAnswersAsync, ct);

    private async Task<IReadOnlyDictionary<string, string>> LoadFormulaAnswersAsync()
    {
        var ct = CancellationToken.None;
        var requests = questions[MessageLanguage.Japanese].Values.Where(question => question.Formula is not null)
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

    [GeneratedRegex(@"^(?:\+|-|\*|/|0|-?[1-9][0-9]{0,63})$", RegexOptions.CultureInvariant)]
    private static partial Regex SyntaxToken();

    [GeneratedRegex(@"^(?:(?:opening|debit|credit|closing):[^\s:][^\s]*|revenue|expenses|netIncome|assets|liabilities|equity|openingUnclosedIncome|totalEquity|cash|openingCash|operating|investing|financing|netChange)$",
        RegexOptions.CultureInvariant)]
    private static partial Regex ValueName();

    // The page sends back a chosen option as the browser shows it, white space trimmed and runs of it collapsed, so an
    // option that grading accepts and matches is at most MaxAnswerLength characters of words between single spaces.
    [GeneratedRegex(@"\A\S+(?: \S+)*\z", RegexOptions.CultureInvariant)]
    private static partial Regex Answerable();

    // Checks the shape of the data only. Evaluating a formula, and so its stack and unknown names, is Core's job.
    private static LessonQuestion Validate(string lessonId, LessonQuestion question)
    {
        if (question.Formula is null &&
            question.Answer is { } answer && question.Options is { Count: >= 2 } options &&
            options.All(option => option is { Length: <= MaxAnswerLength } && Answerable().IsMatch(option)) &&
            options.Distinct(StringComparer.Ordinal).Count() == options.Count && options.Contains(answer, StringComparer.Ordinal))
            return question;

        if (question.Formula is { Count: > 0 } formula && formula.Count <= MaxTokens &&
            question.Answer is null && question.Options is null &&
            formula.All(token => token is not null && token.Length <= 128 &&
                (SyntaxToken().IsMatch(token) || ValueName().IsMatch(token))))
            return question;
        throw new InvalidDataException($"Invalid question {lessonId}/{question.Id}: it needs its answer among 2 or more " +
            $"distinct options of at most {MaxAnswerLength} characters, words between single spaces, or only a formula.");
    }
}
