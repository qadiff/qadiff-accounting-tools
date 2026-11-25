using Qadiff.Accounting;

internal sealed record AllowanceProfile(
    string ReceivableAccount, string AllowanceAccount, string ChargeAccount, string ReversalAccount, string DefaultRate);

internal sealed record AllowanceResult(string Receivables, string Existing, string Required,
    string Increase, string Reversal, RateInput RateInput, RateResult RateResult, int RoundingRevision, DraftEntry? Entry);

internal static class AllowanceAdjustment
{
    // The memo of the proposed entry, which becomes the learner's draft.
    private static readonly Text ProvisionMemo = new("貸倒引当金の繰入", "Provision for doubtful accounts");
    private static readonly Text ReversalMemo = new("貸倒引当金の戻入", "Reversal of allowance for doubtful accounts");

    public static bool TryRate(string? text, NumberCulture culture, out DecimalText rate) =>
        culture.TryRead(text, out rate) && rate.IsPercentage;

    public static void Validate(string lessonId, AllowanceProfile profile, IReadOnlyList<LessonAccount> accounts,
        HashSet<string> used)
    {
        (string Id, AccountKind Kind)[] roles = [(profile.ReceivableAccount, AccountKind.Asset),
            (profile.AllowanceAccount, AccountKind.Asset), (profile.ChargeAccount, AccountKind.Expense),
            (profile.ReversalAccount, AccountKind.Revenue)];
        if (roles.Select(role => role.Id).Distinct(StringComparer.Ordinal).Count() != roles.Length ||
            !TryRate(profile.DefaultRate, NumberCulture.Canonical, out _) || roles.Any(role => !used.Contains(role.Id) ||
                !accounts.Any(account => account.Id == role.Id && account.Kind == role.Kind)))
            throw new InvalidDataException($"Lesson {lessonId} has invalid allowance settings.");
    }

    public static async Task<AllowanceResult> CalculateAsync(AccountingCoreClient core, AllowanceProfile profile,
        AccountingInput input, StatementReporting reporting, DecimalText rate, RoundingSettings settings,
        MessageLanguage language, CancellationToken ct)
    {
        var ledger = await core.CalculateAsync(input, ct);
        var receivables = ClosingBalance(ledger, profile.ReceivableAccount);
        if (receivables[0] == '-')
            throw new DraftInputException("INVALID_ALLOWANCE_BALANCE", Messages.InvalidAllowanceBalance);

        var rateInput = new RateInput(receivables, 0, rate.MinorUnits,
            DecimalText.PowerOfTen(rate.Scale + 2), new(settings.Mode, 0));
        var rateResult = await core.CalculateRateAsync(rateInput, ct);
        var required = rateResult.Amount;
        if (rateResult.Scale != 0 || !DecimalText.IsCanonicalInteger(required) || required[0] == '-')
            throw new InvalidDataException("Core returned an invalid allowance target.");

        // Core computes the existing balance, the shortfall of receivables against the target and both adjustments
        // from its own closing balances, passed back as literals. An allowance account with no balance row is "0".
        string[] existing = ["0", ClosingBalance(ledger, profile.AllowanceAccount), "-"];
        string[] difference = [required, .. existing, "-"];
        var values = await core.CalculateExpressionsAsync(
        [
            new("existing", existing),
            new("headroom", [receivables, required, "-"]),
            new("increase", [.. difference, "0", "max"]),
            new("reversal", ["0", .. difference, "-", "0", "max"])
        ], null, ct);
        string[] ids = ["existing", "headroom", "increase", "reversal"];
        if (values.Count != ids.Length || values.Zip(ids).Any(pair => pair.First.Id != pair.Second ||
            pair.First.Denominator != "1" || !DecimalText.IsCanonicalInteger(pair.First.Numerator)))
            throw new InvalidDataException("Core returned unexpected allowance values.");
        var existingAmount = values[0].Numerator;
        if (existingAmount[0] == '-')
            throw new DraftInputException("INVALID_ALLOWANCE_BALANCE", Messages.InvalidAllowanceBalance);
        if (values[1].Numerator[0] == '-')
            throw new InvalidDataException("Core returned an invalid allowance target.");

        var increase = values[2].Numerator;
        var reversal = values[3].Numerator;
        DraftEntry? proposal = null;
        if (increase != "0" || reversal != "0")
        {
            var raise = increase != "0";
            var amount = raise ? increase : reversal;
            if (amount.Length > 18 || input.Entries.Count >= 100)
                throw new DraftInputException("ALLOWANCE_LIMIT", Messages.AllowanceLimit);
            var ids2 = input.Entries.Select(entry => entry.Id).ToHashSet(StringComparer.Ordinal);
            var id = "allowance-adjustment";
            for (var index = 2; ids2.Contains(id); index++)
                id = $"allowance-adjustment-{index}";
            var debit = raise ? profile.ChargeAccount : profile.AllowanceAccount;
            var credit = raise ? profile.AllowanceAccount : profile.ReversalAccount;
            var title = (raise ? ProvisionMemo : ReversalMemo).In(language);
            proposal = new(id, title, [new(debit, PostingSide.Debit, amount), new(credit, PostingSide.Credit, amount)], true);
            var postings = new JournalEntry(id, [new(debit, LessonLedger.Unit, amount), new(credit, LessonLedger.Unit, $"-{amount}")]);
            await core.CalculateStatementsAsync(input with { Entries = [.. input.Entries, postings] }, reporting, ct);
        }

        return new(receivables, existingAmount, required, increase, reversal, rateInput, rateResult, settings.Revision, proposal);
    }

    private static string ClosingBalance(AccountingResult ledger, string account)
    {
        var closing = ledger.Rows.SingleOrDefault(row => row.Account == account)?.Closing ?? "0";
        return DecimalText.IsCanonicalInteger(closing) ? closing : throw new InvalidDataException("Core returned an invalid balance.");
    }
}
