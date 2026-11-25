namespace Qadiff.Accounting;

// Monetary values are canonical integer strings in the unit's declared scale.
public sealed record UnitDefinition(string Id, int Scale);
public sealed record Posting(string Account, string Unit, string Amount);
public sealed record JournalEntry(string Id, IReadOnlyList<Posting> Postings);
public sealed record AccountingInput(
    IReadOnlyList<UnitDefinition> Units,
    IReadOnlyList<Posting> Opening,
    IReadOnlyList<JournalEntry> Entries);
public sealed record BalanceRow(
    string Account, string Unit, string Opening, string Debit, string Credit, string Closing);
public sealed record AccountingResult(
    IReadOnlyList<BalanceRow> Rows, IReadOnlyList<Posting> CarryForward);
public sealed record CheckResult(bool Valid, IReadOnlyList<string> Errors);

public sealed record ClosingRule(IReadOnlyList<string> TemporaryAccounts, string ClearingAccount, string EntryId);
public sealed record ClosingResult(IReadOnlyList<JournalEntry> ClosingEntries, AccountingResult Ledger);

public enum RoundingMode { Floor, Ceiling, TowardZero, AwayFromZero, HalfAwayFromZero }
public sealed record RoundingRule(RoundingMode Mode, int Scale);
/// <summary>An amount in minor units at the source scale, a signed rational rate, and the output rounding rule.</summary>
public sealed record RateInput(string Amount, int SourceScale, string Numerator, string Denominator, RoundingRule Rounding);
/// <summary>Rounded minor units at the requested scale and the unreduced exact fraction in major units.</summary>
public sealed record RateResult(string Amount, int Scale, string ExactNumerator, string ExactDenominator);

public enum AccountKind { Cash, Asset, Liability, Equity, Revenue, Expense }
public enum CashActivity { Operating, Investing, Financing, Transfer }

public sealed record ReportAccount(string Account, AccountKind Kind);
public sealed record CashAllocationPart(CashActivity Activity, string Amount);
/// <summary>Allocates the cash posting at the zero-based index in the named journal entry.</summary>
public sealed record CashAllocation(string EntryId, int PostingIndex, IReadOnlyList<CashAllocationPart> Parts);
public sealed record StatementReporting(IReadOnlyList<ReportAccount> Accounts, IReadOnlyList<CashAllocation> CashAllocations);

public sealed record StatementLine(string Account, string Amount);
public sealed record StatementSection(IReadOnlyList<StatementLine> Lines, string Total);
public sealed record ProfitAndLoss(StatementSection Revenue, StatementSection Expenses, string NetIncome);
public sealed record BalanceSheet(
    StatementSection Assets, StatementSection Liabilities, StatementSection Equity,
    string OpeningUnclosedIncome, string PeriodNetIncome, string TotalEquity, string CashAndEquivalents);
public sealed record CashFlow(
    string OpeningCash, string Operating, string Investing, string Financing, string NetChange, string ClosingCash);
public sealed record UnitStatements(string Unit, ProfitAndLoss ProfitAndLoss, BalanceSheet BalanceSheet, CashFlow CashFlow);
public sealed record StatementsResult(IReadOnlyList<UnitStatements> Statements);

// Exact expressions (Core SPEC section 12). Tokens are postfix: operators, canonical integers or value names.
public sealed record ExpressionRequest(string Id, IReadOnlyList<string> Tokens, RoundingRule? Rounding = null);
/// <summary>The ledger whose trial balance and statements an expression can name.</summary>
public sealed record ExpressionLedger(AccountingInput Input, StatementReporting Reporting, string Unit);
/// <summary>An exact fraction in lowest terms; <c>Amount</c> and <c>Scale</c> are set when the request had a rounding rule.</summary>
public sealed record ExpressionValue(string Id, string Numerator, string Denominator, string? Amount = null, int? Scale = null);

// Worksheet views, entry totals and cost-volume-profit (Core SPEC section 13). Every amount comes from Core.
/// <summary>One account's eight worksheet columns; the adjustment columns are gross turnover of the adjusting entries.</summary>
public sealed record WorksheetRow(
    string Account, string TrialDebit, string TrialCredit, string AdjustmentDebit, string AdjustmentCredit,
    string IncomeDebit, string IncomeCredit, string PositionDebit, string PositionCredit);
/// <summary>The profit (or loss) line: an income-statement debit and a balance-sheet credit, reversed for a loss.</summary>
public sealed record WorksheetProfitLine(string IncomeDebit, string IncomeCredit, string PositionDebit, string PositionCredit);
public sealed record WorksheetTotals(
    string TrialDebit, string TrialCredit, string AdjustmentDebit, string AdjustmentCredit,
    string IncomeDebit, string IncomeCredit, string PositionDebit, string PositionCredit);
public sealed record TrialBalanceTotals(string Opening, string Debit, string Credit, string Closing);
public sealed record UnitWorksheet(
    string Unit, IReadOnlyList<WorksheetRow> Rows, string Profit, WorksheetProfitLine ProfitLine,
    WorksheetTotals Totals, TrialBalanceTotals TrialBalance, string LiabilitiesAndEquity);
public sealed record AccountLedgerLine(string Entry, string Debit, string Credit, string Balance);
public sealed record AccountLedger(
    string Account, string Unit, string Opening, IReadOnlyList<AccountLedgerLine> Lines, string Closing);
public sealed record EntryTotal(string Entry, string Unit, string Debit, string Credit, bool Balanced);
/// <summary>One posting as nonnegative debit and credit columns, calculated by Core.</summary>
public sealed record PostingColumns(string Entry, string Account, string Unit, string Debit, string Credit);
/// <summary>Each entry's totals per unit, and every posting, in request order, as debit and credit columns.</summary>
public sealed record EntryTotalsResult(IReadOnlyList<EntryTotal> Totals, IReadOnlyList<PostingColumns> Lines);
public sealed record WorksheetResult(
    IReadOnlyList<UnitStatements> Statements, AccountingResult Ledger, IReadOnlyList<UnitWorksheet> Worksheets,
    IReadOnlyList<AccountLedger> AccountLedgers, IReadOnlyList<EntryTotal> EntryTotals);

/// <summary>One quantity of the cost-volume-profit table; <c>Quantity</c> is a JSON number in the protocol.</summary>
public sealed record CostVolumeProfitRow(int Quantity, string Sales, string TotalCost, string Profit);
/// <summary>An exact fraction in lowest terms and its rounded amount at <c>Scale</c>.</summary>
public sealed record RoundedFraction(string Numerator, string Denominator, string Amount, int Scale);
public sealed record BreakEvenPoint(RoundedFraction Quantity, RoundedFraction Sales);
/// <summary><c>Ticks</c> are the five whole-unit y-axis values maxAmount x k/4 (k = 0..4). <c>BreakEven</c> is null when the price does not exceed the variable cost.</summary>
public sealed record CostVolumeProfitResult(
    IReadOnlyList<CostVolumeProfitRow> Rows, string MaxAmount, IReadOnlyList<string> Ticks, BreakEvenPoint? BreakEven = null);

/// <summary>A trusted, external transformation of draft entries. It has no authority to post.</summary>
public interface IDraftJournalPolicy
{
    string Id { get; }
    string Version { get; }
    IReadOnlyList<JournalEntry> Propose(IReadOnlyList<JournalEntry> draftEntries);
}

public sealed record PolicyCalculation(
    string PolicyId, string PolicyVersion,
    AccountingInput Before, AccountingInput Proposed, AccountingResult Result);

public sealed class CoreInputException(string message) : Exception(message);

// Subsidiary registers (Core SPEC section 11). Optional properties are null when they do not apply and are
// omitted from the request; amounts and quantities are canonical integer strings in minor units.
public sealed record RegisterAccounts(
    string? Control = null, string? OpeningOffset = null, string? Cost = null,
    string? Accumulated = null, string? Gain = null, string? Loss = null);
public sealed record RegisterSourceEvent(
    string Id, string Kind, string? Party = null, string? Document = null, string? Item = null,
    string? Quantity = null, string? Amount = null, string? Residual = null, int? Life = null,
    string? Accumulated = null, int? Periods = null, string? Proceeds = null, string? Offset = null,
    int? DueDay = null);
public sealed record ExternalBalance(string Account, string Amount);
/// <summary>The request of one register: <c>Type</c> is receivables, payables, inventory or assets.</summary>
public sealed record SubsidiaryRegisterRequest(
    string Type, UnitDefinition Unit, RegisterAccounts Accounts, IReadOnlyList<RegisterSourceEvent> Events,
    string? Method = null, RoundingMode? Rounding = null, int? AsOfDay = null,
    IReadOnlyList<ExternalBalance>? External = null);

public sealed record RegisterLot(string Quantity, string Amount, string? Receipt = null);
public sealed record RegisterDocument(string Document, string Original, string Balance, int? DueDay = null, int? OverdueDays = null);
/// <summary>A union over the register types: properties that do not apply to the event are null.</summary>
public sealed record RegisterMovement(
    string Id, string Kind, string? Party = null, string? Document = null, string? Item = null,
    string? Quantity = null, string? Amount = null, string? Balance = null,
    string? BalanceQuantity = null, string? BalanceAmount = null, IReadOnlyList<RegisterLot>? Allocations = null,
    string? Gross = null, string? Accumulated = null, string? BookValue = null, int? Elapsed = null,
    string? Depreciation = null, string? DisposedCost = null, string? DisposedAccumulated = null,
    string? Proceeds = null, string? GainOrLoss = null);
/// <summary>A union over the register types: a party with documents, an item with stock, or an asset.</summary>
public sealed record RegisterBalance(
    string? Party = null, string? Balance = null, IReadOnlyList<RegisterDocument>? Documents = null,
    string? Item = null, string? Quantity = null, string? Amount = null, IReadOnlyList<RegisterLot>? Layers = null,
    string? Gross = null, string? Accumulated = null, string? BookValue = null, string? Residual = null,
    int? Life = null, int? Elapsed = null, bool? Disposed = null);
public sealed record RegisterReconciliation(
    string Account, string Detail, string Ledger, string LedgerDifference, bool LedgerMatches,
    string? External = null, string? ExternalDifference = null, bool? ExternalMatches = null);
public sealed record RegisterResult(
    IReadOnlyList<RegisterMovement> Movements, IReadOnlyList<RegisterBalance> Balances,
    IReadOnlyList<Posting> Opening, IReadOnlyList<JournalEntry> Entries, AccountingResult Ledger,
    IReadOnlyList<RegisterReconciliation> Reconciliation);
