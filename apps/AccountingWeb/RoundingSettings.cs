using System.Text.Json;
using System.Text.Json.Serialization;
using Qadiff.Accounting;

internal sealed record RoundingSettings(
    RoundingMode Mode,
    [property: JsonNumberHandling(JsonNumberHandling.Strict)] int Scale,
    string Basis,
    [property: JsonNumberHandling(JsonNumberHandling.Strict)] int Revision)
{
    public static bool IsValid(RoundingMode mode, int scale, string basis) =>
        Enum.IsDefined(mode) && scale is >= 0 and <= RateDecimal.MaxScale && basis is "line" or "total";
}

internal sealed record RoundingSettingsUpdate(
    RoundingMode Mode, [property: JsonNumberHandling(JsonNumberHandling.Strict)] int Scale, string Basis);

internal sealed class RoundingSettingsStore : IDisposable
{
    private static readonly RoundingSettings Defaults = new(RoundingMode.HalfAwayFromZero, 4, "total", 1);
    private readonly string path;
    private readonly JsonSerializerOptions json;
    private readonly SemaphoreSlim writeLock = new(1);
    private RoundingSettings current;

    public RoundingSettingsStore(IConfiguration configuration, JsonSerializerOptions apiJson)
    {
        var configuredPath = configuration["ACCOUNTING_SETTINGS_PATH"];
        if (string.IsNullOrWhiteSpace(configuredPath))
            configuredPath = configuration["Accounting:SettingsPath"];
        path = Path.GetFullPath(string.IsNullOrWhiteSpace(configuredPath)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData,
                    Environment.SpecialFolderOption.DoNotVerify),
                "Qadiff", "AccountingWeb", "rounding.json")
            : configuredPath);
        json = new JsonSerializerOptions(apiJson) { WriteIndented = true, PropertyNameCaseInsensitive = false };
        current = Load();
    }

    public RoundingSettings Current => Volatile.Read(ref current);

    private RoundingSettings Load()
    {
        try
        {
            using var stream = File.OpenRead(path);
            var saved = JsonSerializer.Deserialize<RoundingSettings>(stream, json);
            if (saved is null || saved.Revision < 1 || !RoundingSettings.IsValid(saved.Mode, saved.Scale, saved.Basis))
                throw new InvalidDataException($"Invalid rounding settings in {path}.");
            return saved;
        }
        catch (IOException exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return Defaults;
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException($"Invalid rounding settings in {path}.", exception);
        }
    }

    public async Task<RoundingSettings> SaveAsync(RoundingSettingsUpdate update, CancellationToken ct)
    {
        await writeLock.WaitAsync(ct);
        try
        {
            if (current.Mode == update.Mode && current.Scale == update.Scale && current.Basis == update.Basis)
                return current;
            var next = new RoundingSettings(update.Mode, update.Scale, update.Basis, checked(current.Revision + 1));
            var directory = Path.GetDirectoryName(path)!;
            Directory.CreateDirectory(directory);
            var temporaryPath = Path.Combine(directory, $".{Path.GetFileName(path)}.{Guid.NewGuid():N}.tmp");
            try
            {
                await using (var stream = new FileStream(temporaryPath, FileMode.CreateNew, FileAccess.Write,
                    FileShare.None, bufferSize: 4096, useAsync: true))
                {
                    await JsonSerializer.SerializeAsync(stream, next, json, ct);
                    stream.Flush(flushToDisk: true);
                }

                ct.ThrowIfCancellationRequested();
                File.Move(temporaryPath, path, overwrite: true);
                Volatile.Write(ref current, next);
                return next;
            }
            finally
            {
                try { File.Delete(temporaryPath); }
                catch (Exception exception) when (exception is IOException or UnauthorizedAccessException) { }
            }
        }
        finally
        {
            writeLock.Release();
        }
    }

    public void Dispose() => writeLock.Dispose();
}
