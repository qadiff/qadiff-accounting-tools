using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.RegularExpressions;

internal sealed record LessonQuestion(
    string Id, string Prompt, string Explanation, string? Unit = null,
    IReadOnlyList<string>? Formula = null, string? Answer = null, IReadOnlyList<string>? Options = null);
internal sealed record WorksheetSubmission(IReadOnlyDictionary<string, string?> Answers);
internal sealed record QuestionResult(string Id, bool Correct, string Answer, string Explanation);

internal sealed partial class Worksheet
{
    private readonly Dictionary<string, (LessonQuestion Question, string Expected)> items;

    public Worksheet(Lesson lesson)
    {
        items = (lesson.Questions ?? []).ToDictionary(
            question => question.Id, question => (question, ExpectedAnswer(lesson.Id, question)),
            StringComparer.Ordinal);
    }

    public QuestionResult[] Check(IReadOnlyDictionary<string, string?> answers)
    {
        if (answers.Count == 0)
            throw new DraftInputException("MISSING_ANSWERS", "少なくとも1問に回答してください。");
        return answers.Select(pair =>
        {
            if (!items.TryGetValue(pair.Key, out var item) ||
                pair.Value is not { Length: > 0 and <= 128 } value || string.IsNullOrWhiteSpace(value))
                throw new DraftInputException("INVALID_ANSWER", "設問と回答の入力を確認してください。");
            var correct = item.Question.Formula is null
                ? string.Equals(value.Trim(), item.Expected, StringComparison.Ordinal)
                : TryReadInteger(value, out var number) &&
                    number.ToString(CultureInfo.InvariantCulture) == item.Expected;
            return new QuestionResult(pair.Key, correct, item.Expected, item.Question.Explanation);
        }).ToArray();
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

    private static string ExpectedAnswer(string lessonId, LessonQuestion question)
    {
        if (question.Formula is null &&
            question.Answer is { Length: > 0 } answer && question.Options is { Count: >= 2 } options &&
            options.Distinct(StringComparer.Ordinal).Count() == options.Count && options.Contains(answer, StringComparer.Ordinal))
            return answer;

        if (question.Formula is { Count: > 0 and <= 128 } formula &&
            question.Answer is null && question.Options is null)
        {
            try
            {
                return Evaluate(formula).ToString(CultureInfo.InvariantCulture);
            }
            catch (ArithmeticException exception)
            {
                throw new InvalidDataException($"Invalid arithmetic in {lessonId}/{question.Id}.", exception);
            }
        }
        throw new InvalidDataException($"Invalid question {lessonId}/{question.Id}.");
    }

    private static BigInteger Evaluate(IReadOnlyList<string> formula)
    {
        var stack = new Stack<BigInteger>();
        foreach (var token in formula)
        {
            if (BigInteger.TryParse(token, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value))
            {
                stack.Push(value);
                continue;
            }
            if (!stack.TryPop(out var right) || !stack.TryPop(out var left))
                throw new ArithmeticException("Missing operands.");
            stack.Push(token switch
            {
                "+" => left + right,
                "-" => left - right,
                "*" => left * right,
                "/" when !right.IsZero && (left % right).IsZero => left / right,
                _ => throw new ArithmeticException("Expected a supported operation with an exact integer result.")
            });
        }
        return stack.Count == 1 ? stack.Pop() : throw new ArithmeticException("Expected exactly one result.");
    }
}
