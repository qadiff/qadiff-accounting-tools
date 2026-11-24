using System.Text.RegularExpressions;
using Qadiff.Accounting;

/// <summary>
/// A Core rejection that no endpoint maps to a specific message. It is caused by the submitted data, so it is a
/// client error (422) and not an outage. Transport failures, timeouts and malformed responses stay 503.
/// </summary>
internal static partial class CoreRejection
{
    public static IResult Result(CoreInputException exception)
    {
        // Core reports `CODE` or `CODE:detail`; only a well-formed code is returned, never the detail.
        var code = exception.Message.Split(':')[0];
        return Results.Json(new
        {
            code = "CORE_REJECTED",
            message = "入力をCoreが受け付けませんでした。内容を確認してください。",
            coreCode = CoreCode().IsMatch(code) ? code : "UNKNOWN"
        }, statusCode: 422);
    }

    /// <summary>
    /// Awaits a Core call on the app's own lesson data. Core rejecting that data is a defect in the lesson, not in the
    /// learner's input, so it becomes an <see cref="InvalidDataException"/>, which endpoints report as 503.
    /// </summary>
    public static async Task<T> OnLessonData<T>(Task<T> call)
    {
        try
        {
            return await call;
        }
        catch (CoreInputException exception)
        {
            throw new InvalidDataException($"Core rejected lesson data: {exception.Message}", exception);
        }
    }

    [GeneratedRegex(@"\A[A-Z][A-Z0-9_]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex CoreCode();
}
