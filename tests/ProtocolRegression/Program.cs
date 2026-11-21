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
var reporting = new StatementReporting([], []);
var statements = new StatementsResult([]);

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
    await ExpectException<InvalidDataException>(() => core.CalculateStatementsAsync(input, reporting), response);
    await ExpectException<InvalidDataException>(() => core.CheckStatementsAsync(input, reporting, statements), response);
}

RespondWith("""{"protocolVersion":1,"ok":false,"error":"invalid input"}""");
await ExpectException<CoreInputException>(() => core.CalculateAsync(input), "calculate rejection", "invalid input");
await ExpectException<CoreInputException>(() => core.CheckAsync(input, result), "check rejection", "invalid input");
await ExpectException<CoreInputException>(() => core.CalculateStatementsAsync(input, reporting),
    "calculate statements rejection", "invalid input");
await ExpectException<CoreInputException>(() => core.CheckStatementsAsync(input, reporting, statements),
    "check statements rejection", "invalid input");

RespondWith("""{"protocolVersion":1,"ok":true,"result":{"rows":[]}}""");
await ExpectException<InvalidDataException>(() => core.CalculateAsync(input), "calculate missing carryForward");
RespondWith("""{"protocolVersion":1,"ok":true,"result":{"rows":[null],"carryForward":[]}}""");
await ExpectException<InvalidDataException>(() => core.CalculateAsync(input), "calculate null row");
RespondWith("""{"protocolVersion":1,"ok":true,"valid":false}""");
await ExpectException<InvalidDataException>(() => core.CheckAsync(input, result), "check missing errors");
RespondWith("""{"protocolVersion":1,"ok":true,"valid":false,"errors":[null]}""");
await ExpectException<InvalidDataException>(() => core.CheckAsync(input, result), "check null error");
await ExpectException<InvalidDataException>(() => core.CheckStatementsAsync(input, reporting, statements),
    "check statements null error");

const string emptyResult = """{"protocolVersion":1,"ok":true,"result":{"rows":[],"carryForward":[]}}""";
RespondWith(emptyResult);
var calculated = await core.CalculateAsync(input);
if (calculated.Rows.Count != 0 || calculated.CarryForward.Count != 0)
    throw new Exception("Expected an empty calculation result.");

RespondWith("""{"protocolVersion":1,"ok":true,"valid":false,"errors":["mismatch"]}""");
var verdict = await core.CheckAsync(input, result);
if (verdict.Valid || !verdict.Errors.SequenceEqual(["mismatch"]))
    throw new Exception("Expected a mismatch verdict with its diagnostic.");

const string statementResponse = """
    {"protocolVersion":1,"ok":true,"result":{"statements":[{
      "unit":"JPY",
      "profitAndLoss":{
        "revenue":{"lines":[{"account":"sales","amount":"12"}],"total":"12"},
        "expenses":{"lines":[],"total":"0"},"netIncome":"12"},
      "balanceSheet":{
        "assets":{"lines":[{"account":"cash","amount":"12"}],"total":"12"},
        "liabilities":{"lines":[],"total":"0"},"equity":{"lines":[],"total":"0"},
        "openingUnclosedIncome":"0","periodNetIncome":"12","totalEquity":"12","cashAndEquivalents":"12"},
      "cashFlow":{
        "openingCash":"0","operating":"12","investing":"0","financing":"0","netChange":"12","closingCash":"12"}
    }]}}
    """;
RespondWith(statementResponse);
var unit = (await core.CalculateStatementsAsync(input, reporting)).Statements.Single();
if (unit.Unit != "JPY" || unit.ProfitAndLoss.Revenue.Lines.Single() != new StatementLine("sales", "12") ||
    unit.BalanceSheet.TotalEquity != "12" || unit.CashFlow.ClosingCash != "12")
    throw new Exception("Expected to decode all three statements for JPY.");

var malformedStatementResults = new[]
{
    """{"protocolVersion":1,"ok":true}""",
    """{"protocolVersion":1,"ok":true,"result":{}}""",
    """{"protocolVersion":1,"ok":true,"result":{"statements":[null]}}""",
    statementResponse.Replace("""{"account":"sales","amount":"12"}""", "null"),
    statementResponse.Replace(",\"closingCash\":\"12\"", ""),
    statementResponse.Replace("\"periodNetIncome\":\"12\"", "\"periodNetIncome\":null")
};
foreach (var response in malformedStatementResults)
{
    RespondWith(response);
    await ExpectException<InvalidDataException>(() => core.CalculateStatementsAsync(input, reporting), response);
}

RespondWith("""{"protocolVersion":1,"ok":true,"valid":false,"errors":["statement mismatch"]}""");
var statementVerdict = await core.CheckStatementsAsync(input, reporting, statements);
if (statementVerdict.Valid || !statementVerdict.Errors.SequenceEqual(["statement mismatch"]))
    throw new Exception("Expected a statement mismatch verdict with its diagnostic.");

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
