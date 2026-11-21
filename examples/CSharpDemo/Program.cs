using System.Globalization;
using System.Numerics;
using Qadiff.Accounting;

if (args is not [_] and not [_, "--statements"])
    throw new ArgumentException("Usage: CSharpDemo /absolute/path/to/accounting-core [--statements]");
var core = new AccountingCoreClient(args[0]);
var input = new AccountingInput(
    [new("JPY", 0), new("USD", 2)],
    [new("cash", "JPY", "100"), new("capital", "JPY", "-100")],
    [new("sale-1", [new("cash", "JPY", "30"), new("sales", "JPY", "-30")]),
     new("sale-2", [new("cash", "USD", "125"), new("sales", "USD", "-125")])]);

// Mode 1: C# calls the Lean implementation.
var calculated = await core.CalculateAsync(input);
Expect(ClosingBalance(calculated, "cash", "JPY") == "130", "cash closing");
Expect((await core.CheckAsync(input, calculated)).Valid, "Lean output checks");

// Mode 2: a separately written C# calculation is checked against Core's reference meaning.
var independent = CalculateInCSharp(input);
Expect((await core.CheckAsync(input, independent)).Valid, "independent C# result");
var changed = independent with
{
    Rows = independent.Rows.Select(r => r.Account == "cash" && r.Unit == "JPY"
        ? r with { Closing = "131" } : r).ToArray()
};
Expect(!(await core.CheckAsync(input, changed)).Valid, "one-unit error is rejected");
Expect(!(await core.CheckAsync(input, independent with { Rows = [] })).Valid, "missing rows rejected");
Expect(!(await core.CheckAsync(input, independent with { Rows = [.. independent.Rows, .. independent.Rows] })).Valid,
    "duplicate rows rejected");

// The hook edits drafts and is followed by complete Core input validation.
var proposed = await core.CalculateDraftAsync(input, new AdjustmentPolicy(false));
Expect(proposed.Before.Entries.Count == 2 && proposed.Proposed.Entries.Count == 3, "before-image retained");
Expect(ClosingBalance(proposed.Result, "cash", "JPY") == "125", "hook calculated");
var replaced = await core.CalculateDraftAsync(input, new ReplacingPolicy());
Expect(input.Entries[0].Postings[0].Account == "cash", "hook cannot mutate caller input");
Expect(replaced.Before.Entries[0].Postings[0].Account == "cash", "hook cannot mutate before-image");
Expect(replaced.Proposed.Entries[0].Postings[0].Account == "bank", "draft account replacement allowed");
Expect(ClosingBalance(replaced.Result, "bank", "JPY") == "30", "replacement revalidated");
try
{
    await core.CalculateDraftAsync(input, new AdjustmentPolicy(true));
    throw new Exception("Unbalanced hook was accepted.");
}
catch (CoreInputException) { }

// A full reversal must cancel each account in each unit, including values beyond Int64.
var huge = BigInteger.Pow(10, 80);
var hugeText = huge.ToString(CultureInfo.InvariantCulture);
var reversed = input with
{
    Opening = [],
    Entries = [new("huge", [new("cash", "USD", hugeText), new("capital", "USD", "-" + hugeText)]),
        new("huge-reversal", [new("cash", "USD", "-" + hugeText), new("capital", "USD", hugeText)])]
};
var cancelled = await core.CalculateAsync(reversed);
Expect(cancelled.Rows.All(r => r.Closing == "0") && cancelled.CarryForward.Count == 0, "exact reversal");
Expect((await core.CheckAsync(reversed, CalculateInCSharp(reversed))).Valid, "BigInteger agreement");
Console.WriteLine("C# integration passed: Lean calls, independent calculation, mismatch rejection, hooks and exact reversal.");

if (args.Length == 2)
    await VerifyStatements(core, input);

static async Task VerifyStatements(AccountingCoreClient core, AccountingInput input)
{
    var statementInput = input with
    {
        Entries = [.. input.Entries,
            new("purchase", [new("cash", "JPY", "-40"), new("expense", "JPY", "12"), new("equipment", "JPY", "28")]),
            new("funding", [new("cash", "JPY", "50"), new("capital", "JPY", "-50")]),
            new("transfer", [new("cash", "JPY", "-15"), new("savings", "JPY", "15")])]
    };
    var reporting = new StatementReporting(
        [new("cash", AccountKind.Cash), new("capital", AccountKind.Equity), new("sales", AccountKind.Revenue),
            new("expense", AccountKind.Expense), new("equipment", AccountKind.Asset), new("savings", AccountKind.Cash)],
        [new("sale-1", 0, [new(CashActivity.Operating, "30")]),
            new("sale-2", 0, [new(CashActivity.Operating, "125")]),
            new("purchase", 0, [new(CashActivity.Operating, "-12"), new(CashActivity.Investing, "-28")]),
            new("funding", 0, [new(CashActivity.Financing, "50")]),
            new("transfer", 0, [new(CashActivity.Transfer, "-15")]),
            new("transfer", 1, [new(CashActivity.Transfer, "15")])]);

    var statements = await core.CalculateStatementsAsync(statementInput, reporting);
    var jpy = statements.Statements.Single(statement => statement.Unit == "JPY");
    var usd = statements.Statements.Single(statement => statement.Unit == "USD");
    Expect(jpy.ProfitAndLoss.NetIncome == "18" && jpy.BalanceSheet.PeriodNetIncome == "18", "JPY net income linkage");
    Expect(jpy.BalanceSheet.Assets.Total == "168" && jpy.BalanceSheet.TotalEquity == "168", "JPY balance sheet");
    Expect(jpy.CashFlow == new CashFlow("100", "18", "-28", "50", "40", "140") &&
        jpy.CashFlow.ClosingCash == jpy.BalanceSheet.CashAndEquivalents, "JPY cash flow linkage");
    Expect(usd.ProfitAndLoss.NetIncome == "125" && usd.CashFlow.ClosingCash == "125", "USD statements are separate");
    Expect((await core.CheckStatementsAsync(statementInput, reporting, statements)).Valid, "generated statements check");
    var changedStatements = statements with
    {
        Statements = statements.Statements.Select(statement => statement.Unit == "JPY"
            ? statement with { CashFlow = statement.CashFlow with { ClosingCash = "141" } } : statement).ToArray()
    };
    Expect(!(await core.CheckStatementsAsync(statementInput, reporting, changedStatements)).Valid,
        "incorrect statement cash rejected");
    var reportingWithoutTransferReceipt = reporting with
    {
        CashAllocations = reporting.CashAllocations.Where(a => a.EntryId != "transfer" || a.PostingIndex != 1).ToArray()
    };
    try
    {
        await core.CalculateStatementsAsync(statementInput, reportingWithoutTransferReceipt);
        throw new Exception("Missing cash allocation was accepted.");
    }
    catch (CoreInputException) { }

    Console.WriteLine("C# integration passed for linked statements.");
}

static void Expect(bool value, string name)
{
    if (!value) throw new Exception($"Failed: {name}");
}

static string ClosingBalance(AccountingResult result, string account, string unit) =>
    result.Rows.Single(row => row.Account == account && row.Unit == unit).Closing;

static AccountingResult CalculateInCSharp(AccountingInput input)
{
    var rows = new Dictionary<(string Account, string Unit), (BigInteger Opening, BigInteger Debit, BigInteger Credit)>();
    foreach (var p in input.Opening)
    {
        var key = (p.Account, p.Unit);
        var r = rows.GetValueOrDefault(key);
        r.Opening += BigInteger.Parse(p.Amount, CultureInfo.InvariantCulture);
        rows[key] = r;
    }
    foreach (var p in input.Entries.SelectMany(e => e.Postings))
    {
        var key = (p.Account, p.Unit);
        var r = rows.GetValueOrDefault(key);
        var n = BigInteger.Parse(p.Amount, CultureInfo.InvariantCulture);
        r.Debit += BigInteger.Max(n, 0);
        r.Credit += BigInteger.Max(-n, 0);
        rows[key] = r;
    }
    string Text(BigInteger n) => n.ToString(CultureInfo.InvariantCulture);
    var report = rows.Select(p => new BalanceRow(p.Key.Account, p.Key.Unit, Text(p.Value.Opening),
        Text(p.Value.Debit), Text(p.Value.Credit), Text(p.Value.Opening + p.Value.Debit - p.Value.Credit))).ToArray();
    return new(report, report.Where(r => r.Closing != "0")
        .Select(r => new Posting(r.Account, r.Unit, r.Closing)).ToArray());
}

sealed class AdjustmentPolicy(bool broken) : IDraftJournalPolicy
{
    public string Id => "example-adjustment";
    public string Version => "1.0.0";
    public IReadOnlyList<JournalEntry> Propose(IReadOnlyList<JournalEntry> entries) =>
        [.. entries, new("adjustment-1", [new("cash", "JPY", "-5"), new("expense", "JPY", broken ? "4" : "5")])];
}

sealed class ReplacingPolicy : IDraftJournalPolicy
{
    public string Id => "example-account-mapping";
    public string Version => "1.0.0";
    public IReadOnlyList<JournalEntry> Propose(IReadOnlyList<JournalEntry> entries)
    {
        // Deliberately mutate the supplied copy to test before-image isolation.
        var postings = (Posting[])entries[0].Postings;
        postings[0] = postings[0] with { Account = "bank" };
        return entries;
    }
}
