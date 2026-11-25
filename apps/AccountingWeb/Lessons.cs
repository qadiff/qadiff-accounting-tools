using System.Text.Json;
using Qadiff.Accounting;

internal enum PostingSide { Debit, Credit }

internal sealed record Lesson(
    string Id, int Grade, string Category, string Title, string Description,
    IReadOnlyList<LessonAccount> Accounts, IReadOnlyList<OpeningLine> Opening,
    IReadOnlyList<DraftEntry> Entries, LessonGuide Guide, LessonSource Source,
    IReadOnlyList<string>? TopicIds = null, IReadOnlyList<LessonQuestion>? Questions = null,
    IReadOnlyList<string>? AdjustmentEntryIds = null, BreakEvenChart? BreakEven = null,
    IReadOnlyList<LessonSourceTable>? SourceTables = null, AllowanceProfile? Allowance = null);
internal sealed record LessonAccount(string Id, string Name, AccountKind Kind);
internal sealed record OpeningLine(string Account, PostingSide Side, string Amount);
internal sealed record LessonGuide(string ProfitAndLoss, string BalanceSheet, string CashFlow, string TryIt);
internal sealed record LessonSource(string Label, string Url);
internal sealed record LessonSourceTable(string Title, IReadOnlyList<string> Headers, IReadOnlyList<IReadOnlyList<string>> Rows);

internal sealed record CalculationRequest(string LessonId, IReadOnlyList<DraftEntry?> Entries,
    IReadOnlyList<OpeningLine?>? Opening = null, string? ClosingAccount = null, string? AllowanceRate = null);
/// <summary>Draft entries whose running debit and credit totals Core calculates; they need not balance.</summary>
internal sealed record JournalTotalsRequest(string LessonId, IReadOnlyList<DraftEntry?> Entries);
internal sealed record DraftEntry(string Id, string Memo, IReadOnlyList<DraftLine?> Lines, bool IsAdjustment = false);
internal sealed record DraftLine(string Account, PostingSide Side, string Amount, CashActivity? Activity = null);

internal sealed class LessonLedger(Lesson lesson)
{
    public const string Unit = "JPY";
    public static readonly UnitDefinition[] Units = [new(Unit, 0)];
    private readonly Dictionary<string, AccountKind> accountKinds =
        lesson.Accounts.ToDictionary(account => account.Id, account => account.Kind, StringComparer.Ordinal);
    private readonly ReportAccount[] accounts =
        lesson.Accounts.Select(account => new ReportAccount(account.Id, account.Kind)).ToArray();
    private readonly Posting[] opening = lesson.Opening
        .Select(line => ToPosting(line.Account, line.Side, line.Amount)).ToArray();
    private volatile string[]? example; // Cached after the first successful Core calculation.

    public AllowanceProfile? Allowance => lesson.Allowance;

    /// <summary>
    /// Compares the learner's journal with the example. Lines are grouped here; Core sums each group, and the
    /// signatures are compared as text. The caller holds a Core capacity lease.
    /// </summary>
    public async Task<bool> MatchesExampleAsync(AccountingCoreClient core, IReadOnlyList<DraftEntry?> drafts, CancellationToken ct)
    {
        var expected = example ??= await CoreRejection.OnLessonData(SignaturesAsync(core, lesson.Entries, ct));
        IReadOnlyList<string> actual = await SignaturesAsync(core, drafts, ct);
        return Enumerable.SequenceEqual(expected, actual, StringComparer.Ordinal);
    }

    public (AccountingInput Input, StatementReporting Reporting) Prepare(
        IReadOnlyList<DraftEntry?> drafts, IReadOnlyList<OpeningLine?>? nextOpening = null)
    {
        if (drafts.Count > 100)
            throw new DraftInputException("INVALID_DRAFT", Messages.TooManyEntries);

        var entryIds = new HashSet<string>(StringComparer.Ordinal);
        var entries = new List<JournalEntry>(drafts.Count);
        var allocations = new List<CashAllocation>();
        foreach (var candidate in drafts)
        {
            var draft = CheckHeader(candidate, entryIds);

            var postings = new List<Posting>(draft.Lines.Count);
            foreach (var line in draft.Lines)
            {
                if (line is null || !accountKinds.TryGetValue(line.Account, out var kind))
                    throw new DraftInputException("INVALID_ACCOUNT", Messages.InvalidAccount, draft.Id);
                if (!IsValidAmount(line.Amount))
                    throw new DraftInputException("INVALID_AMOUNT", Messages.InvalidAmount, draft.Id);
                if ((kind == AccountKind.Cash) != line.Activity.HasValue)
                    throw new DraftInputException("INVALID_ACTIVITY", Messages.InvalidActivity, draft.Id);

                var posting = ToPosting(line.Account, line.Side, line.Amount);
                if (line.Activity is { } activity)
                    allocations.Add(new(draft.Id, postings.Count, [new(activity, posting.Amount)]));
                postings.Add(posting);
            }

            entries.Add(new(draft.Id, postings));
        }

        return (new(Units, nextOpening is null ? opening : PrepareOpening(nextOpening), entries), new(accounts, allocations));
    }

    /// <summary>
    /// The drafts with every amount that is a whole number in the learner's number culture written as canonical
    /// digits. Any other amount is kept as typed, so validation rejects it.
    /// </summary>
    public static IReadOnlyList<DraftEntry?> ReadAmounts(IReadOnlyList<DraftEntry?> drafts, NumberCulture culture) =>
        drafts.Select(draft => draft is null ? null : draft with
        {
            Lines = draft.Lines.Select(line =>
                line is not null && culture.TryRead(line.Amount, out var amount) && amount.Scale == 0
                    ? line with { Amount = amount.MinorUnits } : line).ToArray()
        }).ToArray();

    /// <summary>
    /// Entries for an editor's running totals, which need not balance, and the ids of the entries left out because a
    /// line has no account or no valid amount. An unknown account is still rejected.
    /// </summary>
    public (IReadOnlyList<JournalEntry> Entries, IReadOnlyList<string> Incomplete) PrepareDraftTotals(
        IReadOnlyList<DraftEntry?> drafts)
    {
        if (drafts.Count > 100)
            throw new DraftInputException("INVALID_DRAFT", Messages.TooManyEntries);

        var entryIds = new HashSet<string>(StringComparer.Ordinal);
        var entries = new List<JournalEntry>(drafts.Count);
        var incomplete = new List<string>();
        foreach (var candidate in drafts)
        {
            var draft = CheckHeader(candidate, entryIds);
            var postings = new List<Posting>(draft.Lines.Count);
            foreach (var line in draft.Lines)
            {
                if (line is null || (line.Account.Length > 0 && !accountKinds.ContainsKey(line.Account)))
                    throw new DraftInputException("INVALID_ACCOUNT", Messages.InvalidAccount, draft.Id);
                if (line.Account.Length > 0 && IsValidAmount(line.Amount))
                    postings.Add(ToPosting(line.Account, line.Side, line.Amount));
            }

            if (postings.Count == draft.Lines.Count)
                entries.Add(new(draft.Id, postings));
            else
                incomplete.Add(draft.Id);
        }

        return (entries, incomplete);
    }

    private static DraftEntry CheckHeader(DraftEntry? draft, HashSet<string> entryIds)
    {
        if (draft is null || draft.Id.Length is 0 or > 128 || draft.Id != draft.Id.Trim() ||
            draft.Id.Any(char.IsControl))
            throw new DraftInputException("INVALID_DRAFT", Messages.InvalidEntryId);
        if (!entryIds.Add(draft.Id))
            throw new DraftInputException("DUPLICATE_ENTRY_ID", Messages.DuplicateEntryId, draft.Id);
        if (draft.Memo.Length > 500 || draft.Lines.Count is 0 or > 20)
            throw new DraftInputException("INVALID_DRAFT", Messages.InvalidEntryShape, draft.Id);
        return draft;
    }

    private static bool IsValidAmount(string amount) =>
        amount.Length is > 0 and <= 18 && amount[0] != '0' && amount.All(char.IsAsciiDigit);

    private Posting[] PrepareOpening(IReadOnlyList<OpeningLine?> lines)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return lines.Select(line =>
        {
            if (line is null || !accountKinds.TryGetValue(line.Account, out var kind) || PeriodClosing.IsTemporary(kind) ||
                !seen.Add(line.Account) || line.Amount.Length == 0 ||
                line.Amount.Length > (line.Side == PostingSide.Credit ? 1023 : 1024) || line.Amount[0] == '0' ||
                !line.Amount.All(char.IsAsciiDigit))
                throw new DraftInputException("INVALID_PERIOD_OPENING", Messages.InvalidPeriodOpening);
            return ToPosting(line.Account, line.Side, line.Amount);
        }).ToArray();
    }

    private static Posting ToPosting(string account, PostingSide side, string amount) =>
        new(account, Unit, side == PostingSide.Credit ? $"-{amount}" : amount);

    private static async Task<string[]> SignaturesAsync(
        AccountingCoreClient core, IEnumerable<DraftEntry?> entries, CancellationToken ct)
    {
        var groups = entries.Select(entry => entry!.Lines
            .Select(line => line!)
            .GroupBy(line => (line.Account, line.Side, line.Activity))
            .OrderBy(group => group.Key.Account, StringComparer.Ordinal)
            .ThenBy(group => group.Key.Side)
            .ThenBy(group => group.Key.Activity)
            .ToArray()).ToArray();
        var requests = new List<ExpressionRequest>();
        foreach (var group in groups.SelectMany(entry => entry))
        {
            var tokens = new List<string> { group.First().Amount };
            foreach (var line in group.Skip(1))
                tokens.AddRange([line.Amount, "+"]);
            requests.Add(new($"g{requests.Count}", tokens));
        }

        var values = requests.Count == 0 ? [] : await core.CalculateExpressionsAsync(requests, null, ct);
        if (values.Count != requests.Count || values.Zip(requests).Any(pair => pair.First.Id != pair.Second.Id ||
            pair.First.Denominator != "1"))
            throw new InvalidDataException("Core returned unexpected journal sums.");
        var next = 0;
        return groups.Select(entry => JsonSerializer.Serialize(entry.Select(group => new
            {
                group.Key.Account,
                group.Key.Side,
                group.Key.Activity,
                Amount = values[next++].Numerator
            }).ToArray()))
            .Order(StringComparer.Ordinal)
            .ToArray();
    }
}

internal sealed class DraftInputException(string code, Text text, string? entryId = null) : Exception(text.En)
{
    public string Code { get; } = code;
    public Text Text { get; } = text;
    public string? EntryId { get; } = entryId;
}
