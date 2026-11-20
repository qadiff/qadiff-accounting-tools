using Qadiff.Accounting;

const string stubResponseVariable = "QADIFF_PROTOCOL_REGRESSION_RESPONSE";
const string stubErrorVariable = "QADIFF_PROTOCOL_REGRESSION_ERROR";
const int stubFailureExitCode = 23;
if (Environment.GetEnvironmentVariable(stubResponseVariable) is { } stubResponse)
{
    await Console.In.ReadToEndAsync();
    Console.WriteLine(stubResponse);
    if (Environment.GetEnvironmentVariable(stubErrorVariable) is { } stubError)
    {
        Console.Error.Write(stubError);
        Environment.ExitCode = stubFailureExitCode;
    }

    return;
}

// The SDK starts this test's executable again to serve a canned response over its real pipes.
var core = new AccountingCoreClient(Environment.ProcessPath ?? throw new InvalidOperationException("Missing app executable."));
var input = new AccountingInput([new("JPY", 0)], [], []);
var result = new AccountingResult([], []);

var malformedEnvelopes = new[]
{
    """{"protocolVersion":1}""",
    """{"protocolVersion":1,"ok":null}""",
    """{"protocolVersion":"1","ok":false,"error":"invalid input"}""",
    """{"protocolVersion":2,"ok":false,"error":"invalid input"}""",
    """{"protocolVersion":1,"ok":false}""",
    """{"protocolVersion":1,"ok":false,"error":" "}""",
    """{"protocolVersion":1,"ok":false,"error":42}""",
    """{"protocolVersion":1"""
};
foreach (var response in malformedEnvelopes)
{
    RespondWith(response);
    await ExpectException<InvalidDataException>(() => core.CalculateAsync(input), response);
    await ExpectException<InvalidDataException>(() => core.CheckAsync(input, result), response);
}

RespondWith("""{"protocolVersion":1,"ok":false,"error":"invalid input"}""");
await ExpectException<CoreInputException>(() => core.CalculateAsync(input), "calculate rejection", "invalid input");
await ExpectException<CoreInputException>(() => core.CheckAsync(input, result), "check rejection", "invalid input");

RespondWith("""{"protocolVersion":1,"ok":true,"result":{"rows":[]}}""");
await ExpectException<InvalidDataException>(() => core.CalculateAsync(input), "calculate missing carryForward");
RespondWith("""{"protocolVersion":1,"ok":true,"result":{"rows":[null],"carryForward":[]}}""");
await ExpectException<InvalidDataException>(() => core.CalculateAsync(input), "calculate null row");
RespondWith("""{"protocolVersion":1,"ok":true,"valid":false}""");
await ExpectException<InvalidDataException>(() => core.CheckAsync(input, result), "check missing errors");
RespondWith("""{"protocolVersion":1,"ok":true,"valid":false,"errors":[null]}""");
await ExpectException<InvalidDataException>(() => core.CheckAsync(input, result), "check null error");

const string emptyResult = """{"protocolVersion":1,"ok":true,"result":{"rows":[],"carryForward":[]}}""";
RespondWith(emptyResult);
var calculated = await core.CalculateAsync(input);
if (calculated.Rows.Count != 0 || calculated.CarryForward.Count != 0)
    throw new Exception("Expected an empty calculation result.");

RespondWith("""{"protocolVersion":1,"ok":true,"valid":false,"errors":["mismatch"]}""");
var verdict = await core.CheckAsync(input, result);
if (verdict.Valid || !verdict.Errors.SequenceEqual(["mismatch"]))
    throw new Exception("Expected a mismatch verdict with its diagnostic.");

RespondWith(emptyResult, error: "stub failure");
await ExpectException<InvalidOperationException>(() => core.CalculateAsync(input), "nonzero process exit",
    $"Core exited with code {stubFailureExitCode}: stub failure");

Console.WriteLine("C# protocol regression checks passed.");

static void RespondWith(string response, string? error = null)
{
    Environment.SetEnvironmentVariable(stubResponseVariable, response);
    Environment.SetEnvironmentVariable(stubErrorVariable, error);
}

static async Task ExpectException<T>(Func<Task> operation, string scenario, string? message = null) where T : Exception
{
    try
    {
        await operation();
    }
    catch (T exception) when (message is null || exception.Message == message)
    {
        return;
    }

    throw new Exception($"Expected {typeof(T).Name} for {scenario}.");
}
