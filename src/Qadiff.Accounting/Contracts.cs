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
