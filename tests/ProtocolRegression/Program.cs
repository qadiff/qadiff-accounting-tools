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

// Wire format of the ledger, statement and draft requests, written out literally so a rename would fail here.
var ledgerInput = new AccountingInput(
    [new("JPY", 0), new("USD", 2)],
    [new("cash", "JPY", "1000"), new("capital", "JPY", "-1000")],
    [new("e1", [new("cash", "USD", "250"), new("fees", "USD", "50"), new("sales", "USD", "-300")])]);
const string ledgerInputJson = """
    {"units":[{"id":"JPY","scale":0},{"id":"USD","scale":2}],
     "opening":[{"account":"cash","unit":"JPY","amount":"1000"},{"account":"capital","unit":"JPY","amount":"-1000"}],
     "entries":[{"id":"e1","postings":[
       {"account":"cash","unit":"USD","amount":"250"},
       {"account":"fees","unit":"USD","amount":"50"},
       {"account":"sales","unit":"USD","amount":"-300"}]}]}
    """;
var ledgerResult = new AccountingResult(
    [new("cash", "JPY", "1000", "0", "0", "1000")], [new("cash", "JPY", "1000")]);
const string ledgerResultJson = """
    {"rows":[{"account":"cash","unit":"JPY","opening":"1000","debit":"0","credit":"0","closing":"1000"}],
     "carryForward":[{"account":"cash","unit":"JPY","amount":"1000"}]}
    """;
const string ledgerResponse = """{"protocolVersion":1,"ok":true,"result":{"rows":[],"carryForward":[]}}""";
RespondWith(ledgerResponse, request: $$$"""{"protocolVersion":1,"operation":"calculate","input":{{{ledgerInputJson}}}}""");
await core.CalculateAsync(ledgerInput);
RespondWith("""{"protocolVersion":1,"ok":true,"valid":true,"errors":[]}""",
    request: $$$"""{"protocolVersion":1,"operation":"check","input":{{{ledgerInputJson}}},"result":{{{ledgerResultJson}}}}""");
await core.CheckAsync(ledgerInput, ledgerResult);

var reportingKinds = new (string Account, AccountKind Kind, string Wire)[]
{
    ("cash", AccountKind.Cash, "cash"), ("receivable", AccountKind.Asset, "asset"),
    ("payable", AccountKind.Liability, "liability"), ("capital", AccountKind.Equity, "equity"),
    ("sales", AccountKind.Revenue, "revenue"), ("fees", AccountKind.Expense, "expense")
};
var fullReporting = new StatementReporting(
    reportingKinds.Select(kind => new ReportAccount(kind.Account, kind.Kind)).ToArray(),
    [new("e1", 1, [new(CashActivity.Operating, "100"), new(CashActivity.Investing, "-40"),
                   new(CashActivity.Financing, "30"), new(CashActivity.Transfer, "-90")])]);
const string reportingJson = """
    {"accounts":[
       {"account":"cash","kind":"cash"},{"account":"receivable","kind":"asset"},
       {"account":"payable","kind":"liability"},{"account":"capital","kind":"equity"},
       {"account":"sales","kind":"revenue"},{"account":"fees","kind":"expense"}],
     "cashAllocations":[{"entryId":"e1","postingIndex":1,"parts":[
       {"activity":"operating","amount":"100"},{"activity":"investing","amount":"-40"},
       {"activity":"financing","amount":"30"},{"activity":"transfer","amount":"-90"}]}]}
    """;
RespondWith("""{"protocolVersion":1,"ok":true,"result":{"statements":[]}}""", request:
    $$$"""{"protocolVersion":1,"operation":"calculateStatements","input":{{{ledgerInputJson}}},"reporting":{{{reportingJson}}}}""");
await core.CalculateStatementsAsync(ledgerInput, fullReporting);
RespondWith("""{"protocolVersion":1,"ok":true,"valid":true,"errors":[]}""", request:
    $$$"""{"protocolVersion":1,"operation":"checkStatements","input":{{{ledgerInputJson}}},"reporting":{{{reportingJson}}},"result":{"statements":[]}}""");
await core.CheckStatementsAsync(ledgerInput, fullReporting, statements);

var draftInput = new AccountingInput(
    [new("JPY", 0)], [new("cash", "JPY", "500"), new("capital", "JPY", "-500")],
    [new("d1", [new("cash", "JPY", "100"), new("sales", "JPY", "-100")])]);
RespondWith(ledgerResponse, request: """
    {"protocolVersion":1,"operation":"calculate","input":{
      "units":[{"id":"JPY","scale":0}],
      "opening":[{"account":"cash","unit":"JPY","amount":"500"},{"account":"capital","unit":"JPY","amount":"-500"}],
      "entries":[
        {"id":"d1","postings":[{"account":"cash","unit":"JPY","amount":"100"},{"account":"sales","unit":"JPY","amount":"-100"}]},
        {"id":"adj","postings":[{"account":"fees","unit":"JPY","amount":"10"},{"account":"cash","unit":"JPY","amount":"-10"}]}]}}
    """);
var draft = await core.CalculateDraftAsync(draftInput, new AppendingPolicy());
if (draft.Before.Entries.Select(entry => entry.Id).Single() != "d1" || draft.Proposed.Entries.Count != 2 || draft.Proposed.Entries[1].Id != "adj")
    throw new Exception("Expected the original draft and the proposed entries to be retained.");

// Register requests omit every property that does not apply, since Core rejects unlisted event properties.
var jpy = new UnitDefinition("JPY", 0);
var inventoryRegister = new SubsidiaryRegisterRequest("inventory", jpy, new(Control: "inventory", OpeningOffset: "opening-offset"),
    [new("o1", "opening", Item: "A", Quantity: "3000000", Amount: "100"),
     new("i1", "issue", Item: "A", Quantity: "1000000", Offset: "cost-of-goods-sold")],
    Method: "fifo", Rounding: RoundingMode.HalfAwayFromZero, External: [new("inventory", "60")]);
const string inventoryResponse = """
    {"protocolVersion":1,"ok":true,"result":{
      "movements":[
        {"id":"o1","kind":"opening","item":"A","quantity":"3000000","amount":"100","balanceQuantity":"3000000","balanceAmount":"100"},
        {"id":"i1","kind":"issue","item":"A","quantity":"1000000","amount":"33","balanceQuantity":"2000000","balanceAmount":"67",
         "allocations":[{"receipt":"o1","quantity":"1000000","amount":"33"}]}],
      "balances":[{"item":"A","quantity":"2000000","amount":"67","layers":[{"receipt":"o1","quantity":"2000000","amount":"67"}]}],
      "opening":[{"account":"inventory","unit":"JPY","amount":"100"},{"account":"opening-offset","unit":"JPY","amount":"-100"}],
      "entries":[{"id":"i1","postings":[{"account":"cost-of-goods-sold","unit":"JPY","amount":"33"},{"account":"inventory","unit":"JPY","amount":"-33"}]}],
      "ledger":{"rows":[],"carryForward":[]},
      "reconciliation":[{"account":"inventory","detail":"67","ledger":"67","ledgerDifference":"0","ledgerMatches":true,
        "external":"60","externalDifference":"-7","externalMatches":false}]}}
    """;
RespondWith(inventoryResponse, request: """
    {"protocolVersion":1,"operation":"calculateRegister","register":{
      "type":"inventory","unit":{"id":"JPY","scale":0},"accounts":{"control":"inventory","openingOffset":"opening-offset"},
      "events":[{"id":"o1","kind":"opening","item":"A","quantity":"3000000","amount":"100"},
                {"id":"i1","kind":"issue","item":"A","quantity":"1000000","offset":"cost-of-goods-sold"}],
      "method":"fifo","rounding":"halfAwayFromZero","external":[{"account":"inventory","amount":"60"}]}}
    """);
var inventory = await core.CalculateRegisterAsync(inventoryRegister);
if (inventory.Movements[1].Allocations?.Single().Receipt != "o1" || inventory.Movements[1].Amount != "33" ||
    inventory.Movements[0].Allocations is not null || inventory.Balances.Single().Layers?.Single().Quantity != "2000000" ||
    inventory.Entries.Single().Id != "i1" || inventory.Opening.Count != 2 ||
    inventory.Reconciliation.Single() is not { LedgerMatches: true, ExternalMatches: false, ExternalDifference: "-7" })
    throw new Exception("Expected the inventory register result to be decoded.");

var assetRegister = new SubsidiaryRegisterRequest("assets", jpy,
    new(Cost: "fixed-asset-cost", Accumulated: "accumulated-depreciation", Gain: "asset-disposal-gain",
        Loss: "asset-disposal-loss", OpeningOffset: "opening-offset"),
    [new("a1", "acquire", Item: "M", Amount: "1000", Residual: "100", Life: 3, Offset: "cash"),
     new("d1", "depreciate", Item: "M", Periods: 1, Offset: "depreciation-expense")],
    Rounding: RoundingMode.HalfAwayFromZero);
RespondWith("""
    {"protocolVersion":1,"ok":true,"result":{
      "movements":[
        {"id":"a1","kind":"acquire","item":"M","gross":"1000","accumulated":"0","bookValue":"1000","elapsed":0},
        {"id":"d1","kind":"depreciate","item":"M","gross":"1000","accumulated":"300","bookValue":"700","elapsed":1,"depreciation":"300"}],
      "balances":[{"item":"M","gross":"1000","accumulated":"300","bookValue":"700","residual":"100","life":3,"elapsed":1,"disposed":false}],
      "opening":[],"entries":[],"ledger":{"rows":[],"carryForward":[]},"reconciliation":[]}}
    """, request: """
    {"protocolVersion":1,"operation":"calculateRegister","register":{
      "type":"assets","unit":{"id":"JPY","scale":0},
      "accounts":{"accumulated":"accumulated-depreciation","cost":"fixed-asset-cost","gain":"asset-disposal-gain","loss":"asset-disposal-loss","openingOffset":"opening-offset"},
      "events":[{"id":"a1","kind":"acquire","item":"M","amount":"1000","residual":"100","life":3,"offset":"cash"},
                {"id":"d1","kind":"depreciate","item":"M","periods":1,"offset":"depreciation-expense"}],
      "rounding":"halfAwayFromZero"}}
    """);
var assets = await core.CalculateRegisterAsync(assetRegister);
if (assets.Movements[1].Depreciation != "300" || assets.Movements[1].Elapsed != 1 ||
    assets.Balances.Single() is not { Disposed: false, Life: 3, BookValue: "700" })
    throw new Exception("Expected the asset register result to be decoded.");

foreach (var malformed in new[]
{
    inventoryResponse.Replace("""{"id":"o1","kind":"opening","item":"A","quantity":"3000000","amount":"100","balanceQuantity":"3000000","balanceAmount":"100"}""", "null"),
    inventoryResponse.Replace("""[{"receipt":"o1","quantity":"1000000","amount":"33"}]""", "[null]"),
    inventoryResponse.Replace("\"reconciliation\":[{", "\"reconciliation\":[null,{"),
    inventoryResponse.Replace("\"ledger\":{\"rows\":[]", "\"ledger\":{\"rows\":[null]"),
    inventoryResponse.Replace("\"entries\":", "\"entriez\":"),
})
{
    RespondWith(malformed);
    await ExpectException<InvalidDataException>(() => core.CalculateRegisterAsync(inventoryRegister), "malformed register result");
}

// Exact expressions: the request omits the ledger when null and carries it verbatim otherwise.
var expressions = new[] { new ExpressionRequest("a", ["1", "2", "+"]) };
RespondWith("""{"protocolVersion":1,"ok":true,"result":{"values":[{"id":"a","numerator":"3","denominator":"1"}]}}""",
    request: """{"protocolVersion":1,"operation":"calculateExpressions","expressions":[{"id":"a","tokens":["1","2","+"]}]}""");
var plainValues = await core.CalculateExpressionsAsync(expressions);
if (!plainValues.SequenceEqual([new ExpressionValue("a", "3", "1")]))
    throw new Exception("Expected the decoded expression value.");

var ledgerExpressions = new[]
{
    new ExpressionRequest("n", ["netIncome"], new RoundingRule(RoundingMode.HalfAwayFromZero, 1)),
    new ExpressionRequest("c", ["closing:cash", "3", "/"])
};
RespondWith("""
    {"protocolVersion":1,"ok":true,"result":{"values":[
      {"id":"n","numerator":"-7","denominator":"2","amount":"-35","scale":1},
      {"id":"c","numerator":"1000","denominator":"3"}]}}
    """,
    request: $$$"""
    {"protocolVersion":1,"operation":"calculateExpressions",
     "expressions":[{"id":"n","tokens":["netIncome"],"rounding":{"mode":"halfAwayFromZero","scale":1}},
                    {"id":"c","tokens":["closing:cash","3","/"]}],
     "ledger":{"input":{{{ledgerInputJson}}},"reporting":{"accounts":[{"account":"cash","kind":"cash"}],"cashAllocations":[]},"unit":"JPY"}}
    """);
var ledgerValues = await core.CalculateExpressionsAsync(ledgerExpressions,
    new ExpressionLedger(ledgerInput, new StatementReporting([new("cash", AccountKind.Cash)], []), "JPY"));
if (!ledgerValues.SequenceEqual([new ExpressionValue("n", "-7", "2", "-35", 1), new ExpressionValue("c", "1000", "3")]))
    throw new Exception("Expected decoded fractions and the rounded amount.");

RespondWith("""{"protocolVersion":1,"ok":false,"error":"UNKNOWN_VALUE:a:closing:x"}""");
await ExpectException<CoreInputException>(() => core.CalculateExpressionsAsync(expressions),
    "expression rejection", "UNKNOWN_VALUE:a:closing:x");
var malformedExpressions = new[]
{
    """{"protocolVersion":1,"ok":true}""",
    """{"protocolVersion":1,"ok":true,"result":{}}""",
    """{"protocolVersion":1,"ok":true,"result":{"values":[null]}}""",
    """{"protocolVersion":1,"ok":true,"result":{"values":[{"id":"a","numerator":"3"}]}}""",
    """{"protocolVersion":1,"ok":true,"result":{"values":[{"id":"a","numerator":3,"denominator":"1"}]}}"""
};
foreach (var response in malformedExpressions)
{
    RespondWith(response);
    await ExpectException<InvalidDataException>(() => core.CalculateExpressionsAsync(expressions), response);
}

// Worksheet views, entry totals and cost-volume-profit (Core SPEC section 13).
var worksheetInput = new AccountingInput([new("JPY", 0)], [],
    [new("e1", [new("cash", "JPY", "5"), new("sales", "JPY", "-5")]), new("e2", [new("cash", "JPY", "2"), new("sales", "JPY", "-2")])]);
var worksheetReporting = new StatementReporting([new("cash", AccountKind.Cash), new("sales", AccountKind.Revenue)], []);
const string worksheetResponse = """
    {"protocolVersion":1,"ok":true,"result":{
      "statements":[],
      "ledger":{"rows":[],"carryForward":[]},
      "worksheets":[{"unit":"JPY","profit":"7",
        "rows":[{"account":"cash","trialDebit":"5","trialCredit":"0","adjustmentDebit":"2","adjustmentCredit":"0","incomeDebit":"0","incomeCredit":"0","positionDebit":"7","positionCredit":"0"}],
        "profitLine":{"incomeDebit":"7","incomeCredit":"0","positionDebit":"0","positionCredit":"7"},
        "totals":{"trialDebit":"5","trialCredit":"5","adjustmentDebit":"2","adjustmentCredit":"2","incomeDebit":"7","incomeCredit":"7","positionDebit":"7","positionCredit":"7"},
        "trialBalance":{"opening":"0","debit":"7","credit":"7","closing":"0"},"liabilitiesAndEquity":"7"}],
      "accountLedgers":[{"account":"cash","unit":"JPY","opening":"0","closing":"7",
        "lines":[{"entry":"e1","debit":"5","credit":"0","balance":"5"},{"entry":"e2","debit":"2","credit":"0","balance":"7"}]}],
      "entryTotals":[{"entry":"e1","unit":"JPY","debit":"5","credit":"5","balanced":true}]}}
    """;
RespondWith(worksheetResponse, request: $$$"""
    {"protocolVersion":1,"operation":"calculateWorksheet",
     "input":{"units":[{"id":"JPY","scale":0}],"opening":[],"entries":[
       {"id":"e1","postings":[{"account":"cash","unit":"JPY","amount":"5"},{"account":"sales","unit":"JPY","amount":"-5"}]},
       {"id":"e2","postings":[{"account":"cash","unit":"JPY","amount":"2"},{"account":"sales","unit":"JPY","amount":"-2"}]}]},
     "reporting":{"accounts":[{"account":"cash","kind":"cash"},{"account":"sales","kind":"revenue"}],"cashAllocations":[]},
     "adjustingEntries":["e2"]}
    """);
var worksheet = await core.CalculateWorksheetAsync(worksheetInput, worksheetReporting, ["e2"]);
if (worksheet.Worksheets.Single() is not { Profit: "7", ProfitLine.PositionCredit: "7", TrialBalance.Debit: "7", Totals.PositionDebit: "7", LiabilitiesAndEquity: "7" } sheet ||
    sheet.Rows.Single() is not { Account: "cash", TrialDebit: "5", AdjustmentDebit: "2", PositionDebit: "7" } ||
    worksheet.AccountLedgers.Single() is not { Closing: "7", Lines: [{ Entry: "e1", Balance: "5" }, { Entry: "e2", Balance: "7" }] } ||
    worksheet.EntryTotals.Single() is not { Entry: "e1", Balanced: true, Debit: "5", Credit: "5" })
    throw new Exception("Expected the worksheet result to be decoded.");

RespondWith("""{"protocolVersion":1,"ok":false,"error":"ADJUSTING_ENTRIES:x"}""");
await ExpectException<CoreInputException>(() => core.CalculateWorksheetAsync(worksheetInput, worksheetReporting, ["x"]),
    "worksheet rejection", "ADJUSTING_ENTRIES:x");
foreach (var malformed in new[]
{
    """{"protocolVersion":1,"ok":true}""",
    worksheetResponse.Replace("\"statements\":[]", "\"statements\":[null]"),
    worksheetResponse.Replace("\"ledger\":{\"rows\":[]", "\"ledger\":{\"rows\":[null]"),
    worksheetResponse.Replace("\"rows\":[{\"account\":\"cash\",\"trialDebit\"", "\"rows\":[null,{\"account\":\"cash\",\"trialDebit\""),
    worksheetResponse.Replace("\"worksheets\":[{", "\"worksheets\":[null,{"),
    worksheetResponse.Replace("\"lines\":[{", "\"lines\":[null,{"),
    worksheetResponse.Replace("\"accountLedgers\":[{", "\"accountLedgers\":[null,{"),
    worksheetResponse.Replace("\"entryTotals\":[{", "\"entryTotals\":[null,{"),
    worksheetResponse.Replace("\"profitLine\"", "\"profitLinez\""),
    worksheetResponse.Replace("\"profit\":\"7\"", "\"profit\":7"),
    worksheetResponse.Replace(",\"liabilitiesAndEquity\":\"7\"", ""),
    worksheetResponse.Replace("\"liabilitiesAndEquity\":\"7\"", "\"liabilitiesAndEquity\":7"),
    worksheetResponse.Replace("\"balanced\":true", "\"balanced\":\"true\""),
    worksheetResponse.Replace("\"balanced\":true", "\"balanced\":true,\"balanced\":false")
})
{
    RespondWith(malformed);
    await ExpectException<InvalidDataException>(
        () => core.CalculateWorksheetAsync(worksheetInput, worksheetReporting, []), "malformed worksheet result");
}

var totalsUnits = new UnitDefinition[] { new("JPY", 0) };
var totalsEntries = new JournalEntry[] { new("draft", [new("cash", "JPY", "100"), new("sales", "JPY", "-40")]) };
const string totalsResponse = """
    {"protocolVersion":1,"ok":true,"result":{"lines":[{"entry":"draft","account":"cash","unit":"JPY","debit":"100","credit":"0"},
     {"entry":"draft","account":"sales","unit":"JPY","debit":"0","credit":"40"}],
     "totals":[{"entry":"draft","unit":"JPY","debit":"100","credit":"40","balanced":false}]}}
    """;
RespondWith(totalsResponse, request: """
    {"protocolVersion":1,"operation":"calculateEntryTotals","units":[{"id":"JPY","scale":0}],
     "entries":[{"id":"draft","postings":[{"account":"cash","unit":"JPY","amount":"100"},{"account":"sales","unit":"JPY","amount":"-40"}]}]}
    """);
var totals = await core.CalculateEntryTotalsAsync(totalsUnits, totalsEntries);
if (totals.Totals.Single() is not { Entry: "draft", Unit: "JPY", Debit: "100", Credit: "40", Balanced: false } ||
    totals.Lines is not [{ Account: "cash", Debit: "100", Credit: "0" }, { Account: "sales", Debit: "0", Credit: "40" }])
    throw new Exception("Expected the entry totals and posting columns to be decoded.");
// A zero posting has two zero columns, which is a valid shape.
RespondWith("""{"protocolVersion":1,"ok":true,"result":{"lines":[{"entry":"draft","account":"cash","unit":"JPY","debit":"0","credit":"0"}],"totals":[{"entry":"draft","unit":"JPY","debit":"0","credit":"0","balanced":true}]}}""");
if ((await core.CalculateEntryTotalsAsync(totalsUnits, [new JournalEntry("draft", [new("cash", "JPY", "0")])])).Lines
    is not [{ Debit: "0", Credit: "0" }])
    throw new Exception("Expected a zero posting's columns to be accepted.");
RespondWith("""{"protocolVersion":1,"ok":false,"error":"DUPLICATE_ENTRY_ID:draft"}""");
await ExpectException<CoreInputException>(() => core.CalculateEntryTotalsAsync(totalsUnits, totalsEntries),
    "entry totals rejection", "DUPLICATE_ENTRY_ID:draft");
// Valid lines and totals except for the part under test, so each case fails for its own reason.
static string TotalsResult(string lines, string totals = """[{"entry":"draft","unit":"JPY","debit":"100","credit":"40","balanced":false}]""") =>
    $$$"""{"protocolVersion":1,"ok":true,"result":{"lines":{{{lines}}},"totals":{{{totals}}}}}""";
static string Line(string account, string debit, string credit, string entry = "draft", string unit = "JPY") =>
    $$"""{"entry":"{{entry}}","account":"{{account}}","unit":"{{unit}}","debit":"{{debit}}","credit":"{{credit}}"}""";
static string Lines(params string[] lines) => "[" + string.Join(",", lines) + "]";
var salesLine = Line("sales", "0", "40");
var validLines = Lines(Line("cash", "100", "0"), salesLine);
foreach (var malformed in new[]
{
    """{"protocolVersion":1,"ok":true}""",
    """{"protocolVersion":1,"ok":true,"result":{}}""",
    """{"protocolVersion":1,"ok":true,"result":{"totals":[{"entry":"draft","unit":"JPY","debit":"100","credit":"40","balanced":false}]}}""",
    TotalsResult(validLines, "[null]"),
    TotalsResult("[]"),
    TotalsResult(Lines(salesLine, Line("cash", "100", "0"))),
    TotalsResult(Lines(Line("cash", "100", "0"), salesLine, salesLine)),
    TotalsResult(Lines(Line("bank", "100", "0"), salesLine)),
    TotalsResult(Lines(Line("cash", "100", "0", entry: "other"), salesLine)),
    TotalsResult(Lines(Line("cash", "100", "0", unit: "USD"), salesLine)),
    TotalsResult(Lines(Line("cash", "100", "5"), salesLine)),
    TotalsResult(Lines(Line("cash", "100", "0"), Line("sales", "40", "40"))),
    TotalsResult(Lines(Line("cash", "-100", "0"), salesLine)),
    TotalsResult(Lines(Line("cash", "0100", "0"), salesLine)),
    TotalsResult(Lines(Line("cash", "1e2", "0"), salesLine)),
    TotalsResult(Lines(Line("cash", "", "0"), salesLine)),
    TotalsResult(validLines, """[{"entry":"draft","unit":"JPY","debit":"100","credit":"40"}]"""),
    TotalsResult(validLines, """[{"entry":"draft","unit":"JPY","debit":100,"credit":"40","balanced":false}]""")
})
{
    RespondWith(malformed);
    await ExpectException<InvalidDataException>(
        () => core.CalculateEntryTotalsAsync(totalsUnits, totalsEntries), "malformed entry totals");
}

var cvpRounding = new RoundingRule(RoundingMode.HalfAwayFromZero, 0);
RespondWith("""
    {"protocolVersion":1,"ok":true,"result":{
      "rows":[{"quantity":0,"sales":"0","totalCost":"10","profit":"-10"},{"quantity":1,"sales":"30","totalCost":"15","profit":"15"}],
      "maxAmount":"30","ticks":["0","8","15","23","30"],
      "breakEven":{"quantity":{"numerator":"2","denominator":"3","amount":"1","scale":0},"sales":{"numerator":"20","denominator":"1","amount":"20","scale":0}}}}
    """, request: """
    {"protocolVersion":1,"operation":"calculateCostVolumeProfit","price":"30","variableCost":"5","fixedCost":"10","maxQuantity":1,
     "rounding":{"mode":"halfAwayFromZero","scale":0}}
    """);
var cvp = await core.CalculateCostVolumeProfitAsync("30", "5", "10", 1, cvpRounding);
if (cvp is not { MaxAmount: "30", Ticks: ["0", "8", "15", "23", "30"], Rows: [{ Quantity: 0, TotalCost: "10", Profit: "-10" }, { Quantity: 1, Sales: "30" }],
        BreakEven: { Quantity: { Numerator: "2", Denominator: "3", Amount: "1", Scale: 0 }, Sales.Amount: "20" } })
    throw new Exception("Expected the cost-volume-profit result to be decoded.");
RespondWith("""{"protocolVersion":1,"ok":true,"result":{"rows":[],"maxAmount":"0","ticks":["0","0","0","0","0"]}}""");
if ((await core.CalculateCostVolumeProfitAsync("5", "5", "0", 0, cvpRounding)).BreakEven is not null)
    throw new Exception("Expected no break-even when the price does not exceed the variable cost.");
RespondWith("""{"protocolVersion":1,"ok":false,"error":"CVP_AMOUNT"}""");
await ExpectException<CoreInputException>(() => core.CalculateCostVolumeProfitAsync("x", "5", "0", 0, cvpRounding),
    "cost-volume-profit rejection", "CVP_AMOUNT");
foreach (var malformed in new[]
{
    """{"protocolVersion":1,"ok":true}""",
    """{"protocolVersion":1,"ok":true,"result":{"rows":[]}}""",
    """{"protocolVersion":1,"ok":true,"result":{"rows":[],"maxAmount":"0"}}""",
    """{"protocolVersion":1,"ok":true,"result":{"rows":[],"maxAmount":"0","ticks":["0","0","0","0"]}}""",
    """{"protocolVersion":1,"ok":true,"result":{"rows":[null],"maxAmount":"0","ticks":["0","0","0","0","0"]}}""",
    """{"protocolVersion":1,"ok":true,"result":{"rows":[{"quantity":"0","sales":"0","totalCost":"0","profit":"0"}],"maxAmount":"0","ticks":["0","0","0","0","0"]}}""",
    """{"protocolVersion":1,"ok":true,"result":{"rows":[{"quantity":0,"sales":"0","totalCost":"0"}],"maxAmount":"0","ticks":["0","0","0","0","0"]}}""",
    """{"protocolVersion":1,"ok":true,"result":{"rows":[],"maxAmount":"0","ticks":["0","0","0","0","0"],"breakEven":{"quantity":{"numerator":"1","denominator":"1","amount":"1","scale":0}}}}"""
})
{
    RespondWith(malformed);
    await ExpectException<InvalidDataException>(
        () => core.CalculateCostVolumeProfitAsync("30", "5", "10", 1, cvpRounding), "malformed cost-volume-profit result");
}

// Repeated names are rejected even when no mapped property is affected.
foreach (var response in new[]
{
    """{"protocolVersion":1,"ok":true,"result":{"rows":[],"carryForward":[]},"extra":1,"extra":2}""",
    """{"protocolVersion":1,"ok":true,"result":{"rows":[],"carryForward":[],"extra":1,"extra":2}}""",
    """{"protocolVersion":1,"ok":true,"result":{"rows":[{"account":"cash","unit":"JPY","debit":"1","credit":"0","extra":1,"extra":2}],"carryForward":[]}}"""
})
{
    RespondWith(response);
    await ExpectException<InvalidDataException>(() => core.CalculateAsync(input), response);
}

// Failure injection: a stub that answers only after a long delay and records its process id.
var pidFile = Path.Combine(Path.GetTempPath(), $"qadiff-protocol-regression-{Environment.ProcessId}.pid");
try
{
    RespondWith(emptyResult);
    Environment.SetEnvironmentVariable(stubDelayVariable, "10000");
    Environment.SetEnvironmentVariable(stubPidFileVariable, pidFile);

    var shortCore = new AccountingCoreClient(
        Environment.ProcessPath ?? throw new InvalidOperationException("Missing app executable."),
        TimeSpan.FromMilliseconds(1500));
    await ExpectException<TimeoutException>(() => shortCore.CalculateAsync(input), "core deadline");
    await ExpectStubStopped(pidFile, "after the deadline");

    File.Delete(pidFile);
    using var callerCancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(1500));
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
    // The stub writes its pid first thing, but the process may still be starting when the deadline fires.
    for (var attempt = 0; attempt < 100 && !File.Exists(pidFile); attempt++)
        await Task.Delay(100);
    if (!File.Exists(pidFile))
        throw new Exception($"The stub Core never wrote its pid file {scenario}.");
    int pid;
    for (var attempt = 0; !int.TryParse(await File.ReadAllTextAsync(pidFile), out pid); attempt++)
    {
        if (attempt >= 50) throw new Exception($"The stub Core wrote no pid {scenario}.");
        await Task.Delay(100);
    }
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

sealed class AppendingPolicy : IDraftJournalPolicy
{
    public string Id => "append-adjustment";
    public string Version => "1";

    public IReadOnlyList<JournalEntry> Propose(IReadOnlyList<JournalEntry> draftEntries) =>
        [.. draftEntries, new JournalEntry("adj", [new("fees", "JPY", "10"), new("cash", "JPY", "-10")])];
}
