using Qadiff.Accounting;

/// <summary>
/// A Core rejection that no endpoint maps to a specific message. It is caused by the submitted data, so it is a
/// client error (422) and not an outage. Transport failures, timeouts and malformed responses stay 503.
/// </summary>
internal static class CoreRejection
{
    public static IResult Result(CoreInputException exception)
    {
        // Core reports `CODE` or `CODE:detail`; only the code is returned.
        var colon = exception.Message.IndexOf(':');
        var coreCode = colon > 0 ? exception.Message[..colon] : exception.Message;
        return Results.Json(new
        {
            code = "CORE_REJECTED",
            message = "入力をCoreが受け付けませんでした。内容を確認してください。",
            coreCode
        }, statusCode: 422);
    }
}
