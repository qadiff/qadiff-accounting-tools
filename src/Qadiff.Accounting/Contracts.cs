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
