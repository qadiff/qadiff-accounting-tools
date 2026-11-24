using System.Text.Json;
using Qadiff.Accounting;

const string stubResponseVariable = "QADIFF_PROTOCOL_REGRESSION_RESPONSE";
const string stubErrorVariable = "QADIFF_PROTOCOL_REGRESSION_ERROR";
const string stubRequestVariable = "QADIFF_PROTOCOL_REGRESSION_REQUEST";
const string stubDelayVariable = "QADIFF_PROTOCOL_REGRESSION_DELAY_MS";
const string stubPidFileVariable = "QADIFF_PROTOCOL_REGRESSION_PID_FILE";
const int stubFailureExitCode = 23;
if (Environment.GetEnvironmentVariable(stubResponseVariable) is { } stubResponse)
{
    if (Environment.GetEnvironmentVariable(stubPidFileVariable) is { } stubPidFile)
        await File.WriteAllTextAsync(stubPidFile, Environment.ProcessId.ToString());
    var request = await Console.In.ReadToEndAsync();
    if (Environment.GetEnvironmentVariable(stubDelayVariable) is { } delay)
        await Task.Delay(int.Parse(delay));
    if (Environment.GetEnvironmentVariable(stubRequestVariable) is { } expectedRequest)
    {
        using var actual = JsonDocument.Parse(request);
        using var expected = JsonDocument.Parse(expectedRequest);
        if (!JsonElement.DeepEquals(actual.RootElement, expected.RootElement))
            throw new InvalidDataException($"Expected request {expectedRequest}, received {request}");
    }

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

var duplicateNames = new[]
{
    """{"protocolVersion":1,"ok":true,"ok":true,"result":{"rows":[],"carryForward":[]}}""",
    """{"protocolVersion":1,"ok":true,"result":{"rows":[],"rows":[],"carryForward":[]}}"""
};
foreach (var response in duplicateNames)
{
    RespondWith(response);
    await ExpectException<InvalidDataException>(() => core.CalculateAsync(input), response);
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

var rateInput = new RateInput("-1050", 2, "-2", "3", new(RoundingMode.HalfAwayFromZero, 1));
var rateResult = new RateResult("70", 1, "2100", "300");
const string rateResponse = """
    {"protocolVersion":1,"ok":true,"result":{"amount":"70","scale":1,"exactNumerator":"2100","exactDenominator":"300"}}
    """;
var roundingModes = new (RoundingMode Mode, string WireName)[]
{
    (RoundingMode.Floor, "floor"),
    (RoundingMode.Ceiling, "ceiling"),
    (RoundingMode.TowardZero, "towardZero"),
    (RoundingMode.AwayFromZero, "awayFromZero"),
    (RoundingMode.HalfAwayFromZero, "halfAwayFromZero")
};
foreach (var (mode, wireName) in roundingModes)
{
    var rateRequest = $$"""
        {
          "protocolVersion":1,"operation":"calculateRate",
          "input":{
            "amount":"-1050","sourceScale":2,"numerator":"-2","denominator":"3",
            "rounding":{"mode":"{{wireName}}","scale":1}
          }
        }
        """;
    RespondWith(rateResponse, request: rateRequest);
    var calculatedRate = await core.CalculateRateAsync(rateInput with { Rounding = new(mode, 1) });
    if (calculatedRate != rateResult)
        throw new Exception($"Expected rounded minor units and the unreduced exact fraction for {mode}.");
}

const string checkRateRequest = """
    {"protocolVersion":1,"operation":"checkRate","input":{
      "amount":"-1050","sourceScale":2,"numerator":"-2","denominator":"3","rounding":{"mode":"halfAwayFromZero","scale":1}},
      "result":{"amount":"71","scale":1,"exactNumerator":"2100","exactDenominator":"300"}}
    """;
RespondWith("""{"protocolVersion":1,"ok":true,"valid":false,"errors":["RATE_MISMATCH"]}""", request: checkRateRequest);
var rateVerdict = await core.CheckRateAsync(rateInput, rateResult with { Amount = "71" });
if (rateVerdict.Valid || !rateVerdict.Errors.SequenceEqual(["RATE_MISMATCH"]))
    throw new Exception("Expected a rate mismatch verdict with its diagnostic.");

RespondWith("""{"protocolVersion":1,"ok":true,"valid":true,"errors":[]}""");
var validRateVerdict = await core.CheckRateAsync(rateInput, rateResult);
if (!validRateVerdict.Valid || validRateVerdict.Errors.Count != 0)
    throw new Exception("Expected a successful rate verdict.");

RespondWith("""{"protocolVersion":1,"ok":false,"error":"invalid rate input"}""");
await ExpectException<CoreInputException>(() => core.CalculateRateAsync(rateInput), "calculate rate rejection", "invalid rate input");
await ExpectException<CoreInputException>(() => core.CheckRateAsync(rateInput, rateResult), "check rate rejection", "invalid rate input");

var malformedRateResults = new[]
{
    """{"protocolVersion":1,"ok":true}""",
    """{"protocolVersion":1,"ok":true,"result":{"amount":"70","scale":1,"exactNumerator":"2100"}}""",
    """{"protocolVersion":1,"ok":true,"result":{"amount":"70","scale":1,"exactNumerator":"2100","exactDenominator":null}}""",
    """{"protocolVersion":1,"ok":true,"result":{"amount":"70","scale":"1","exactNumerator":"2100","exactDenominator":"300"}}"""
};
foreach (var response in malformedRateResults)
{
    RespondWith(response);
    await ExpectException<InvalidDataException>(() => core.CalculateRateAsync(rateInput), response);
}

RespondWith("""{"protocolVersion":1,"ok":true,"valid":false}""");
await ExpectException<InvalidDataException>(() => core.CheckRateAsync(rateInput, rateResult), "check rate missing errors");

var closingRule = new ClosingRule(["sales"], "retained", "close-1");
const string closingRequest = """
    {"protocolVersion":1,"operation":"calculateClosing","input":{"units":[{"id":"JPY","scale":0}],"opening":[],"entries":[]},
     "closing":{"temporaryAccounts":["sales"],"clearingAccount":"retained","entryId":"close-1"}}
    """;
RespondWith("""{"protocolVersion":1,"ok":true,"result":{"closingEntries":[],"ledger":{"rows":[],"carryForward":[]}}}""",
    request: closingRequest);
var closing = await core.CalculateClosingAsync(input, closingRule);
if (closing.ClosingEntries.Count != 0 || closing.Ledger.CarryForward.Count != 0)
    throw new Exception("Expected no transfers for an empty period.");

const string closingCheckRequest = """
    {"protocolVersion":1,"operation":"checkClosing","input":{"units":[{"id":"JPY","scale":0}],"opening":[],"entries":[]},
     "closing":{"temporaryAccounts":["sales"],"clearingAccount":"retained","entryId":"close-1"},
     "result":{"closingEntries":[],"ledger":{"rows":[],"carryForward":[]}}}
    """;
RespondWith("""{"protocolVersion":1,"ok":true,"valid":false,"errors":["CLOSING_MISMATCH"]}""", request: closingCheckRequest);
var closingVerdict = await core.CheckClosingAsync(input, closingRule, closing);
if (closingVerdict.Valid || !closingVerdict.Errors.SequenceEqual(["CLOSING_MISMATCH"]))
    throw new Exception("Expected the closing mismatch diagnostic.");

RespondWith("""{"protocolVersion":1,"ok":true,"result":{"closingEntries":[null],"ledger":{"rows":[],"carryForward":[]}}}""");
await ExpectException<InvalidDataException>(() => core.CalculateClosingAsync(input, closingRule), "null closing entry");
RespondWith("""{"protocolVersion":1,"ok":true,"result":{"closingEntries":[],"ledger":{"rows":[],"carryForward":[null]}}}""");
await ExpectException<InvalidDataException>(() => core.CalculateClosingAsync(input, closingRule), "null post-closing carry");

RespondWith(emptyResult, error: "stub failure");
await ExpectException<InvalidOperationException>(() => core.CalculateAsync(input), "nonzero process exit",
    $"Core exited with code {stubFailureExitCode}: stub failure");

// Failure injection: a stub that answers only after a long delay and records its process id.
var pidFile = Path.Combine(Path.GetTempPath(), $"qadiff-protocol-regression-{Environment.ProcessId}.pid");
try
{
    RespondWith(emptyResult);
    Environment.SetEnvironmentVariable(stubDelayVariable, "10000");
    Environment.SetEnvironmentVariable(stubPidFileVariable, pidFile);

    var shortCore = new AccountingCoreClient(
        Environment.ProcessPath ?? throw new InvalidOperationException("Missing app executable."),
        TimeSpan.FromMilliseconds(300));
    await ExpectException<TimeoutException>(() => shortCore.CalculateAsync(input), "core deadline");
    await ExpectStubStopped(pidFile, "after the deadline");

    File.Delete(pidFile);
    using var callerCancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(200));
    try
    {
        await core.CalculateAsync(input, callerCancel.Token);
        throw new Exception("Expected caller cancellation to stop the call.");
    }
    catch (TimeoutException)
    {
        throw new Exception("Caller cancellation must not be reported as a timeout.");
    }
    catch (OperationCanceledException)
    {
    }

    await ExpectStubStopped(pidFile, "after caller cancellation");
}
finally
{
    Environment.SetEnvironmentVariable(stubDelayVariable, null);
    Environment.SetEnvironmentVariable(stubPidFileVariable, null);
    File.Delete(pidFile);
}

Console.WriteLine("C# protocol regression checks passed.");

static void RespondWith(string response, string? error = null, string? request = null)
{
    Environment.SetEnvironmentVariable(stubResponseVariable, response);
    Environment.SetEnvironmentVariable(stubErrorVariable, error);
    Environment.SetEnvironmentVariable(stubRequestVariable, request);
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

static async Task ExpectStubStopped(string pidFile, string scenario)
{
    var pid = int.Parse(await File.ReadAllTextAsync(pidFile));
    for (var attempt = 0; attempt < 50; attempt++)
    {
        try
        {
            using var stub = System.Diagnostics.Process.GetProcessById(pid);
            if (stub.HasExited) return;
        }
        catch (ArgumentException)
        {
            return;
        }

        await Task.Delay(100);
    }

    throw new Exception($"Expected the stub Core (pid {pid}) to be killed {scenario}.");
}
