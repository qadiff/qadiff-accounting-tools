using System.ComponentModel;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Qadiff.Accounting;

/// <summary>Calls a locally installed, versioned Core binary.</summary>
public sealed class AccountingCoreClient
{
    private static readonly JsonSerializerOptions RequestJson = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters =
        {
            new JsonStringEnumConverter<AccountKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
            new JsonStringEnumConverter<CashActivity>(JsonNamingPolicy.CamelCase, allowIntegerValues: false),
            new JsonStringEnumConverter<RoundingMode>(JsonNamingPolicy.CamelCase, allowIntegerValues: false)
        }
    };
    private static readonly JsonSerializerOptions ResponseJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        AllowDuplicateProperties = false,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true
    };
    private readonly string executable;
    private readonly TimeSpan timeout;

    public AccountingCoreClient(string executable, TimeSpan? timeout = null)
    {
        this.executable = Path.GetFullPath(executable);
        if (!File.Exists(this.executable)) throw new FileNotFoundException("Core binary not found.", this.executable);
        this.timeout = timeout ?? TimeSpan.FromSeconds(30);
        if (this.timeout <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(timeout));
    }

    public async Task<AccountingResult> CalculateAsync(AccountingInput input, CancellationToken ct = default)
    {
        var response = await SendAsync<AccountingResult>(new { protocolVersion = 1, operation = "calculate", input }, ct);
        var result = response.Result ?? throw new InvalidDataException("Core response omitted result.");
        CheckLedger(result);
        return result;
    }

    public async Task<RegisterResult> CalculateRegisterAsync(SubsidiaryRegisterRequest register, CancellationToken ct = default)
    {
        var response = await SendAsync<RegisterResult>(new { protocolVersion = 1, operation = "calculateRegister", register }, ct);
        var result = response.Result ?? throw new InvalidDataException("Core response omitted result.");
        CheckRegister(result);
        return result;
    }

    public async Task<CheckResult> CheckAsync(
        AccountingInput input, AccountingResult result, CancellationToken ct = default)
    {
        var response = await SendAsync<AccountingResult>(new { protocolVersion = 1, operation = "check", input, result }, ct);
        return ReadVerdict(response);
    }

    public async Task<ClosingResult> CalculateClosingAsync(
        AccountingInput input, ClosingRule closing, CancellationToken ct = default)
    {
        var response = await SendAsync<ClosingResult>(new { protocolVersion = 1, operation = "calculateClosing", input, closing }, ct);
        var result = response.Result ?? throw new InvalidDataException("Core response omitted result.");
        if (result.ClosingEntries.Count > 1 || result.ClosingEntries.Any(entry =>
            entry is null || entry.Postings.Count == 0 || entry.Postings.Any(posting => posting is null)))
            throw new InvalidDataException("Core response contained invalid closing entries.");
        CheckLedger(result.Ledger);
        return result;
    }

    public async Task<CheckResult> CheckClosingAsync(
        AccountingInput input, ClosingRule closing, ClosingResult result, CancellationToken ct = default)
    {
        var response = await SendAsync<ClosingResult>(new { protocolVersion = 1, operation = "checkClosing", input, closing, result }, ct);
        return ReadVerdict(response);
    }

    public async Task<RateResult> CalculateRateAsync(RateInput input, CancellationToken ct = default)
    {
        var response = await SendAsync<RateResult>(new { protocolVersion = 1, operation = "calculateRate", input }, ct);
        return response.Result ?? throw new InvalidDataException("Core response omitted result.");
    }

    public async Task<CheckResult> CheckRateAsync(RateInput input, RateResult result, CancellationToken ct = default)
    {
        var response = await SendAsync<RateResult>(new { protocolVersion = 1, operation = "checkRate", input, result }, ct);
        return ReadVerdict(response);
    }

    public async Task<StatementsResult> CalculateStatementsAsync(
        AccountingInput input, StatementReporting reporting, CancellationToken ct = default)
    {
        var response = await SendAsync<StatementsResult>(
            new { protocolVersion = 1, operation = "calculateStatements", input, reporting }, ct);
        var result = response.Result ?? throw new InvalidDataException("Core response omitted result.");
        foreach (var statement in result.Statements)
        {
            if (statement is null)
                throw new InvalidDataException("Core result contained a null unit statement.");
            CheckSectionLines(statement.ProfitAndLoss.Revenue);
            CheckSectionLines(statement.ProfitAndLoss.Expenses);
            CheckSectionLines(statement.BalanceSheet.Assets);
            CheckSectionLines(statement.BalanceSheet.Liabilities);
            CheckSectionLines(statement.BalanceSheet.Equity);
        }
        return result;
    }

    public async Task<CheckResult> CheckStatementsAsync(
        AccountingInput input, StatementReporting reporting, StatementsResult result, CancellationToken ct = default)
    {
        var response = await SendAsync<StatementsResult>(
            new { protocolVersion = 1, operation = "checkStatements", input, reporting, result }, ct);
        return ReadVerdict(response);
    }

    public async Task<WorksheetResult> CalculateWorksheetAsync(
        AccountingInput input, StatementReporting reporting, IReadOnlyList<string> adjustingEntryIds,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(adjustingEntryIds);
        var response = await SendAsync<WorksheetResult>(
            new { protocolVersion = 1, operation = "calculateWorksheet", input, reporting, adjustingEntries = adjustingEntryIds }, ct);
        var result = response.Result ?? throw new InvalidDataException("Core response omitted result.");
        if (result.Statements.Any(statement => statement is null))
            throw new InvalidDataException("Core result contained a null unit statement.");
        foreach (var statement in result.Statements)
        {
            CheckSectionLines(statement.ProfitAndLoss.Revenue);
            CheckSectionLines(statement.ProfitAndLoss.Expenses);
            CheckSectionLines(statement.BalanceSheet.Assets);
            CheckSectionLines(statement.BalanceSheet.Liabilities);
            CheckSectionLines(statement.BalanceSheet.Equity);
        }
        CheckLedger(result.Ledger);
        if (result.Worksheets.Any(sheet => sheet is null || sheet.Rows.Any(row => row is null)) ||
            result.AccountLedgers.Any(ledger => ledger is null || ledger.Lines.Any(line => line is null)) ||
            result.EntryTotals.Any(total => total is null))
            throw new InvalidDataException("Core worksheet result contained a null element.");
        return result;
    }

    public async Task<EntryTotalsResult> CalculateEntryTotalsAsync(
        IReadOnlyList<UnitDefinition> units, IReadOnlyList<JournalEntry> entries, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(units);
        ArgumentNullException.ThrowIfNull(entries);
        var response = await SendAsync<EntryTotalsResult>(
            new { protocolVersion = 1, operation = "calculateEntryTotals", units, entries }, ct);
        var result = response.Result ?? throw new InvalidDataException("Core response omitted result.");
        if (result.Totals.Any(total => total is null))
            throw new InvalidDataException("Core result contained a null entry total.");
        // The lines must be the request's postings in order, so callers can pair them by position, each with one
        // canonical nonnegative column and a "0" as Core's `sides` returns them, so callers can tell which column
        // Core filled. Whether that column matches the posting's amount is Core's proof, not checked here.
        var postings = entries.SelectMany(entry => entry.Postings.Select(posting => (entry.Id, posting))).ToArray();
        if (result.Lines.Count != postings.Length || result.Lines.Zip(postings).Any(pair => pair.First is null ||
                pair.First.Entry != pair.Second.Id || pair.First.Account != pair.Second.posting.Account ||
                pair.First.Unit != pair.Second.posting.Unit || !IsColumnPair(pair.First.Debit, pair.First.Credit)))
            throw new InvalidDataException("Core posting columns did not match the request.");
        return result;
    }

    // A shape check of Core's strings; no amount is read as a number.
    private static bool IsColumnPair(string debit, string credit) =>
        IsMagnitude(debit) && IsMagnitude(credit) && (debit == "0" || credit == "0");

    private static bool IsMagnitude(string value) =>
        value.Length > 0 && value.All(char.IsAsciiDigit) && (value == "0" || value[0] != '0');

    public async Task<CostVolumeProfitResult> CalculateCostVolumeProfitAsync(
        string price, string variableCost, string fixedCost, int maxQuantity, RoundingRule rounding,
        CancellationToken ct = default)
    {
        var response = await SendAsync<CostVolumeProfitResult>(
            new { protocolVersion = 1, operation = "calculateCostVolumeProfit", price, variableCost, fixedCost, maxQuantity, rounding }, ct);
        var result = response.Result ?? throw new InvalidDataException("Core response omitted result.");
        if (result.Rows.Any(row => row is null))
            throw new InvalidDataException("Core result contained a null cost-volume-profit row.");
        if (result.Ticks.Count != 5 || result.Ticks.Any(tick => tick is null))
            throw new InvalidDataException("Core result did not contain five cost-volume-profit ticks.");
        return result;
    }

    public async Task<IReadOnlyList<ExpressionValue>> CalculateExpressionsAsync(
        IReadOnlyList<ExpressionRequest> expressions, ExpressionLedger? ledger = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(expressions);
        var response = await SendAsync<ExpressionsResult>(
            new { protocolVersion = 1, operation = "calculateExpressions", expressions, ledger }, ct);
        var result = response.Result ?? throw new InvalidDataException("Core response omitted result.");
        if (result.Values.Any(value => value is null))
            throw new InvalidDataException("Core result contained a null expression value.");
        return result.Values;
    }

    public async Task<PolicyCalculation> CalculateDraftAsync(
        AccountingInput input, IDraftJournalPolicy policy, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(policy);
        var policyId = policy.Id;
        var version = policy.Version;
        if (string.IsNullOrWhiteSpace(policyId) || string.IsNullOrWhiteSpace(version))
            throw new ArgumentException("A policy requires an id and version.", nameof(policy));

        // Separate copies: a policy cannot rewrite the before-image by mutating its argument.
        var before = CopySnapshot(input, input.Entries);
        var drafts = CopyEntries(before.Entries);
        var entries = policy.Propose(drafts) ?? throw new InvalidDataException("Policy returned null.");
        var proposed = CopySnapshot(before, entries);
        var result = await CalculateAsync(proposed, ct); // Always validates the complete proposed input.
        return new(policyId, version, before, proposed, result);
    }

    private static void CheckSectionLines(StatementSection section)
    {
        if (section.Lines.Any(line => line is null))
            throw new InvalidDataException("Core statement section contained a null line.");
    }

    private static void CheckRegister(RegisterResult result)
    {
        if (result.Movements.Any(row => row is null || row.Allocations?.Any(lot => lot is null) == true) ||
            result.Balances.Any(row => row is null || row.Documents?.Any(document => document is null) == true ||
                row.Layers?.Any(lot => lot is null) == true) ||
            result.Opening.Any(posting => posting is null) ||
            result.Entries.Any(entry => entry is null || entry.Postings.Any(posting => posting is null)) ||
            result.Reconciliation.Any(row => row is null))
            throw new InvalidDataException("Core register result contained a null element.");
        CheckLedger(result.Ledger);
    }

    private static void CheckLedger(AccountingResult result)
    {
        if (result.Rows.Any(row => row is null) || result.CarryForward.Any(posting => posting is null))
            throw new InvalidDataException("Core result contained a null row or carry-forward posting.");
    }

    private static CheckResult ReadVerdict<TResult>(Envelope<TResult> response) where TResult : class
    {
        var valid = response.Valid ?? throw new InvalidDataException("Core response omitted valid.");
        var errors = response.Errors ?? throw new InvalidDataException("Core response omitted errors.");
        if (errors.Any(error => error is null)) throw new InvalidDataException("Core response contained a null error.");
        return new(valid, errors);
    }

    private static AccountingInput CopySnapshot(AccountingInput source, IReadOnlyList<JournalEntry> entries) =>
        new(source.Units.ToArray(), source.Opening.ToArray(), CopyEntries(entries));

    private static JournalEntry[] CopyEntries(IReadOnlyList<JournalEntry> entries) =>
        entries.Select(entry => entry with { Postings = entry.Postings.ToArray() }).ToArray();

    private async Task<Envelope<TResult>> SendAsync<TResult>(object request, CancellationToken ct) where TResult : class
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(timeout);
        var token = deadline.Token;
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(executable)
            {
                UseShellExecute = false,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardInputEncoding = new UTF8Encoding(false),
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8,
                CreateNoWindow = true
            }
        };
        process.Start();
        string output;
        string error;
        try
        {
            // Drain both pipes concurrently so an error cannot deadlock the caller.
            var outputTask = process.StandardOutput.ReadToEndAsync(token);
            var errorTask = process.StandardError.ReadToEndAsync(token);
            await process.StandardInput.WriteAsync(JsonSerializer.Serialize(request, RequestJson).AsMemory(), token);
            process.StandardInput.Close();
            await process.WaitForExitAsync(token);
            output = await outputTask;
            error = await errorTask;
        }
        catch (Exception exception)
        {
            try { if (!process.HasExited) process.Kill(entireProcessTree: true); }
            catch (Exception killFailure) when (killFailure is InvalidOperationException or Win32Exception) { } // already exited
            await process.WaitForExitAsync(CancellationToken.None);
            // Only the deadline fired: the caller's token distinguishes a timeout from caller cancellation.
            if (exception is OperationCanceledException && deadline.IsCancellationRequested && !ct.IsCancellationRequested)
                throw new TimeoutException($"Core did not respond within {timeout}.", exception);
            throw;
        }
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"Core exited with code {process.ExitCode}: {error}");

        return ParseResponse<TResult>(output);
    }

    private static Envelope<TResult> ParseResponse<TResult>(string output) where TResult : class
    {
        Envelope<TResult> response;
        try
        {
            // The serializer only rejects repeated names on mapped properties, so check the raw text as well.
            using (JsonDocument.Parse(output, new JsonDocumentOptions { AllowDuplicateProperties = false })) { }
            response = JsonSerializer.Deserialize<Envelope<TResult>>(output, ResponseJson)
                ?? throw new InvalidDataException("Empty Core response.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("Malformed Core response.", exception);
        }

        if (response.ProtocolVersion != 1) throw new InvalidDataException("Unsupported Core protocol.");
        if (response.Ok) return response;
        if (string.IsNullOrWhiteSpace(response.Error))
            throw new InvalidDataException("Core rejection omitted an error message.");
        throw new CoreInputException(response.Error);
    }


    private sealed record ExpressionsResult(IReadOnlyList<ExpressionValue> Values);

    private sealed record Envelope<TResult>(
        int ProtocolVersion, bool Ok, TResult? Result = null, bool? Valid = null,
        IReadOnlyList<string>? Errors = null, string? Error = null) where TResult : class;
}
