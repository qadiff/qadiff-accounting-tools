using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace Qadiff.Accounting;

/// <summary>Both supported modes call the same locally installed, versioned Core binary.</summary>
public sealed class AccountingCoreClient
{
    private static readonly JsonSerializerOptions RequestJson = new(JsonSerializerDefaults.Web);
    private static readonly JsonSerializerOptions ResponseJson = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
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
        var response = await SendAsync(new { protocolVersion = 1, operation = "calculate", input }, ct);
        var result = response.Result ?? throw new InvalidDataException("Core response omitted result.");
        if (result.Rows.Any(row => row is null) || result.CarryForward.Any(posting => posting is null))
            throw new InvalidDataException("Core result contained a null row or carry-forward posting.");
        return result;
    }

    public async Task<CheckResult> CheckAsync(
        AccountingInput input, AccountingResult result, CancellationToken ct = default)
    {
        var response = await SendAsync(new { protocolVersion = 1, operation = "check", input, result }, ct);
        var valid = response.Valid ?? throw new InvalidDataException("Core response omitted valid.");
        var errors = response.Errors ?? throw new InvalidDataException("Core response omitted errors.");
        if (errors.Any(error => error is null)) throw new InvalidDataException("Core response contained a null error.");
        return new(valid, errors);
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

    private static AccountingInput CopySnapshot(AccountingInput source, IReadOnlyList<JournalEntry> entries) =>
        new(source.Units.ToArray(), source.Opening.ToArray(), CopyEntries(entries));

    private static JournalEntry[] CopyEntries(IReadOnlyList<JournalEntry> entries) =>
        entries.Select(entry => entry with { Postings = entry.Postings.ToArray() }).ToArray();

    private async Task<Envelope> SendAsync(object request, CancellationToken ct)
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
        catch
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            await process.WaitForExitAsync(CancellationToken.None);
            throw;
        }
        if (process.ExitCode != 0)
            throw new InvalidOperationException($"Core exited with code {process.ExitCode}: {error}");

        return ParseResponse(output);
    }

    private static Envelope ParseResponse(string output)
    {
        Envelope response;
        try
        {
            response = JsonSerializer.Deserialize<Envelope>(output, ResponseJson)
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

    private sealed record Envelope(
        int ProtocolVersion, bool Ok, AccountingResult? Result = null, bool? Valid = null,
        IReadOnlyList<string>? Errors = null, string? Error = null);
}
