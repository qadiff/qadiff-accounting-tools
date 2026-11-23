using System.Globalization;
using System.Numerics;
using Qadiff.Accounting;

internal sealed record AllowanceProfile(
    string ReceivableAccount, string AllowanceAccount, string ChargeAccount, string ReversalAccount, string DefaultRate);

internal sealed record AllowanceResult(string Receivables, string Existing, string Required,
    string Increase, string Reversal, RateInput RateInput, RateResult RateResult, int RoundingRevision, DraftEntry? Entry);

internal static class AllowanceAdjustment
{
    public static bool TryRate(string? text, out RateDecimal rate) => RateDecimal.TryParse(text, out rate) &&
        rate.MinorUnits >= 0 && rate.MinorUnits <= 100 * BigInteger.Pow(10, rate.Scale);

    public static void Validate(string lessonId, AllowanceProfile profile, IReadOnlyList<LessonAccount> accounts,
        HashSet<string> used)
    {
        (string Id, AccountKind Kind)[] roles = [(profile.ReceivableAccount, AccountKind.Asset),
            (profile.AllowanceAccount, AccountKind.Asset), (profile.ChargeAccount, AccountKind.Expense),
            (profile.ReversalAccount, AccountKind.Revenue)];
        if (roles.Select(role => role.Id).Distinct(StringComparer.Ordinal).Count() != roles.Length ||
            !TryRate(profile.DefaultRate, out _) || roles.Any(role => !used.Contains(role.Id) ||
                !accounts.Any(account => account.Id == role.Id && account.Kind == role.Kind)))
            throw new InvalidDataException($"Lesson {lessonId} has invalid allowance settings.");
    }

    public static async Task<AllowanceResult> CalculateAsync(AccountingCoreClient core, AllowanceProfile profile,
        AccountingInput input, StatementReporting reporting, RateDecimal rate, RoundingSettings settings, CancellationToken ct)
    {
        var ledger = await core.CalculateAsync(input, ct);
        var receivables = ClosingBalance(ledger, profile.ReceivableAccount);
        var existing = -ClosingBalance(ledger, profile.AllowanceAccount);
        if (receivables < 0 || existing < 0)
            throw new DraftInputException("INVALID_ALLOWANCE_BALANCE", "売掛金の借方残高と貸倒引当金の貸方残高を確認してください。");

        var rateInput = new RateInput(RateDecimal.FormatInteger(receivables), 0, RateDecimal.FormatInteger(rate.MinorUnits),
            RateDecimal.FormatInteger(BigInteger.Pow(10, rate.Scale + 2)), new(settings.Mode, 0));
        var rateResult = await core.CalculateRateAsync(rateInput, ct);
        var required = ReadAmount(rateResult.Amount);
        if (rateResult.Scale != 0 || required < 0 || required > receivables)
            throw new InvalidDataException("Core returned an invalid allowance target.");

        var difference = required - existing;
        var increase = RateDecimal.FormatInteger(BigInteger.Max(difference, 0));
        var reversal = RateDecimal.FormatInteger(BigInteger.Max(-difference, 0));
        DraftEntry? proposal = null;
        if (difference != 0)
        {
            var amount = RateDecimal.FormatInteger(BigInteger.Abs(difference));
            if (amount.Length > 18 || input.Entries.Count >= 100)
                throw new DraftInputException("ALLOWANCE_LIMIT", "調整仕訳は18桁以内で、全体で100仕訳まで入力できます。");
            var ids = input.Entries.Select(entry => entry.Id).ToHashSet(StringComparer.Ordinal);
            var id = "allowance-adjustment";
            for (var index = 2; ids.Contains(id); index++)
                id = $"allowance-adjustment-{index}";
            var debit = difference > 0 ? profile.ChargeAccount : profile.AllowanceAccount;
            var credit = difference > 0 ? profile.AllowanceAccount : profile.ReversalAccount;
            var title = difference > 0 ? "貸倒引当金の繰入" : "貸倒引当金の戻入";
            proposal = new(id, title, [new(debit, PostingSide.Debit, amount), new(credit, PostingSide.Credit, amount)], true);
            var postings = new JournalEntry(id, [new(debit, LessonLedger.Unit, amount), new(credit, LessonLedger.Unit, $"-{amount}")]);
            await core.CalculateStatementsAsync(input with { Entries = [.. input.Entries, postings] }, reporting, ct);
        }

        return new(RateDecimal.FormatInteger(receivables), RateDecimal.FormatInteger(existing), RateDecimal.FormatInteger(required),
            increase, reversal, rateInput, rateResult, settings.Revision, proposal);
    }

    private static BigInteger ClosingBalance(AccountingResult ledger, string account) =>
        ReadAmount(ledger.Rows.SingleOrDefault(row => row.Account == account)?.Closing ?? "0");

    private static BigInteger ReadAmount(string amount) => BigInteger.TryParse(amount,
        NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var number)
        ? number : throw new InvalidDataException("Core returned an invalid balance.");
}
