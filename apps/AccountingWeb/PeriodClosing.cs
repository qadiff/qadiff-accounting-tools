using Qadiff.Accounting;

internal sealed record ClosedPeriod(
    string SummaryAccount, string ClosingAccount, UnitStatements Statements,
    AccountingResult Unadjusted, AccountingResult Adjusted,
    IReadOnlyList<JournalEntry> ClosingEntries, AccountingResult Closed, IReadOnlyList<OpeningLine> NextOpening,
    IReadOnlyList<IReadOnlyList<ClosingColumn>> ClosingColumns,
    UnitWorksheet Worksheet, IReadOnlyList<AccountLedger> AccountLedgers);
/// <summary>A closing posting split into nonnegative debit and credit columns by the sign of its canonical amount.</summary>
internal sealed record ClosingColumn(string Account, string Debit, string Credit);

internal static class PeriodClosing
{
    public static bool IsTemporary(AccountKind kind) => kind is AccountKind.Revenue or AccountKind.Expense;

    private static LessonAccount? RetainedAccount(Lesson lesson) => lesson.Accounts.FirstOrDefault(account =>
        account.Kind == AccountKind.Equity && account.Name == "繰越利益剰余金");

    public static Lesson AddRetainedAccount(Lesson lesson)
    {
        if (lesson.Accounts.Count == 0 || RetainedAccount(lesson) is not null)
            return lesson;
        var ids = lesson.Accounts.Select(account => account.Id).ToHashSet(StringComparer.Ordinal);
        var account = new LessonAccount(FreshId("period-retained-earnings", ids), "繰越利益剰余金", AccountKind.Equity);
        return lesson with { Accounts = [.. lesson.Accounts, account] };
    }

    public static string? DefaultAccount(Lesson lesson) => RetainedAccount(lesson)?.Id;

    public static bool IsClosingAccount(StatementReporting reporting, string? account) => reporting.Accounts.Any(item =>
        item.Account == account && item.Kind == AccountKind.Equity);

    public static async Task<ClosedPeriod> CalculateAsync(AccountingCoreClient core, CalculationRequest request,
        AccountingInput input, StatementReporting reporting, UnitStatements statement, WorksheetResult book,
        UnitWorksheet worksheet, CancellationToken ct)
    {
        var adjustmentIds = request.Entries.Where(entry => entry!.IsAdjustment).Select(entry => entry!.Id)
            .ToHashSet(StringComparer.Ordinal);
        var adjusted = book.Ledger;
        var unadjusted = adjustmentIds.Count == 0 ? adjusted : await core.CalculateAsync(
            input with { Entries = input.Entries.Where(entry => !adjustmentIds.Contains(entry.Id)).ToArray() }, ct);

        var accountIds = reporting.Accounts.Select(account => account.Account).ToHashSet(StringComparer.Ordinal);
        var summary = FreshId("period-income-summary", accountIds);
        var temporary = reporting.Accounts.Where(account => IsTemporary(account.Kind)).Select(account => account.Account).ToArray();
        var entryIds = input.Entries.Select(entry => entry.Id).ToHashSet(StringComparer.Ordinal);
        var first = await core.CalculateClosingAsync(input,
            new(temporary, summary, FreshId("period-close-income", entryIds)), ct);
        var second = await core.CalculateClosingAsync(input with { Entries = [.. input.Entries, .. first.ClosingEntries] },
            new([summary], request.ClosingAccount!, FreshId("period-close-equity", entryIds)), ct);
        var opening = second.Ledger.CarryForward.Select(posting => posting.Amount.StartsWith('-')
            ? new OpeningLine(posting.Account, PostingSide.Credit, posting.Amount[1..])
            : new OpeningLine(posting.Account, PostingSide.Debit, posting.Amount)).ToArray();
        return new(summary, request.ClosingAccount!, statement, unadjusted, adjusted,
            [.. first.ClosingEntries, .. second.ClosingEntries], second.Ledger, opening,
            [.. first.ClosingEntries.Concat(second.ClosingEntries).Select(entry => (IReadOnlyList<ClosingColumn>)entry.Postings
                .Select(posting => posting.Amount.StartsWith('-')
                    ? new ClosingColumn(posting.Account, "0", posting.Amount[1..])
                    : new ClosingColumn(posting.Account, posting.Amount, "0")).ToArray())],
            worksheet, book.AccountLedgers);
    }

    private static string FreshId(string prefix, HashSet<string> used)
    {
        var id = prefix;
        for (var index = 2; !used.Add(id); index++)
            id = $"{prefix}-{index}";
        return id;
    }
}
