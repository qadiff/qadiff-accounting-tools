using System.ComponentModel;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;
using Qadiff.Accounting;

const int maxRequestBytes = 256 * 1024;
var builder = WebApplication.CreateBuilder(new WebApplicationOptions
{
    Args = args,
    ContentRootPath = AppContext.BaseDirectory
});
if (string.IsNullOrWhiteSpace(builder.Configuration["urls"]))
    builder.WebHost.UseUrls("http://localhost:5080");
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = maxRequestBytes);
builder.Services.AddResponseCompression();
builder.Services.ConfigureHttpJsonOptions(options =>
{
    var json = options.SerializerOptions;
    json.RespectNullableAnnotations = true;
    json.RespectRequiredConstructorParameters = true;
    json.UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow;
    json.AllowDuplicateProperties = false;
    json.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
    json.Converters.Add(new JsonStringEnumConverter<AccountKind>(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
    json.Converters.Add(new JsonStringEnumConverter<PostingSide>(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
    json.Converters.Add(new JsonStringEnumConverter<CashActivity>(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
});

var executable = builder.Configuration["ACCOUNTING_CORE_BIN"];
if (string.IsNullOrWhiteSpace(executable))
    executable = builder.Configuration["Accounting:CoreExecutable"];
if (string.IsNullOrWhiteSpace(executable))
    throw new InvalidOperationException("Set ACCOUNTING_CORE_BIN or Accounting:CoreExecutable to the Accounting Core executable.");
var core = new AccountingCoreClient(executable);

var app = builder.Build();
var json = app.Services.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;
var curriculum = Curriculum.Load(app.Environment.ContentRootPath, json);
var catalog = curriculum.Lessons.Select(lesson => new
{
    lesson.Id, lesson.Grade, lesson.Category, lesson.Title, lesson.Description,
    lesson.Accounts, lesson.Opening, lesson.Entries, lesson.Guide, lesson.Source, lesson.TopicIds,
    lesson.AdjustmentEntryIds, lesson.BreakEven,
    Questions = lesson.Questions?.Select(question => new
    {
        question.Id, question.Prompt, question.Unit, question.Options
    }).ToArray()
}).ToArray();
var ledgers = curriculum.Lessons.ToDictionary(lesson => lesson.Id, lesson => new LessonLedger(lesson), StringComparer.Ordinal);
var worksheets = curriculum.Lessons.Where(lesson => lesson.Questions is { Count: > 0 })
    .ToDictionary(lesson => lesson.Id, lesson => new Worksheet(lesson), StringComparer.Ordinal);
using var coreCapacity = new ConcurrencyLimiter(new ConcurrencyLimiterOptions
{
    PermitLimit = 2,
    QueueLimit = 16,
    QueueProcessingOrder = QueueProcessingOrder.OldestFirst
});

app.UseResponseCompression();
app.UseDefaultFiles();
app.UseStaticFiles();
app.MapGet("/health", () => Results.Ok());
app.MapGet("/api/lessons", () => Results.Ok(catalog));
app.MapGet("/api/coverage", () => Results.Ok(new
{
    Edition = "2026年度",
    SourceUrl = "https://www.kentei.ne.jp/bookkeeping/exam-list",
    LessonCount = catalog.Length,
    curriculum.Topics
}));
app.MapPost("/api/lessons/{lessonId}/answers", async (string lessonId, HttpRequest request, CancellationToken ct) =>
{
    if (!worksheets.TryGetValue(lessonId, out var sheet))
        return Error(404, "UNKNOWN_WORKSHEET", "この確認問題は見つかりません。");
    var (submission, invalid) = await ReadJson<WorksheetSubmission>(request, ct);
    if (invalid is not null)
        return invalid;
    try
    {
        return Results.Ok(new { Answers = sheet.Check(submission!.Answers) });
    }
    catch (DraftInputException exception)
    {
        return Error(400, exception.Code, exception.Message);
    }
});
app.MapPost("/api/calculate", async (HttpRequest request, CancellationToken ct) =>
{
    var (calculation, invalid) = await ReadJson<CalculationRequest>(request, ct);
    if (invalid is not null)
        return invalid;
    if (!ledgers.TryGetValue(calculation!.LessonId, out var ledger))
        return Error(404, "UNKNOWN_LESSON", "指定されたレッスンが見つかりません。");

    AccountingInput input;
    StatementReporting reporting;
    try
    {
        (input, reporting) = ledger.Prepare(calculation.Entries);
    }
    catch (DraftInputException exception)
    {
        return Error(400, exception.Code, exception.Message, exception.EntryId);
    }

    using var lease = await coreCapacity.AcquireAsync(cancellationToken: ct);
    if (!lease.IsAcquired)
        return Error(503, "CORE_BUSY", "計算が混み合っています。少し待ってからもう一度お試しください。");
    try
    {
        var result = await core.CalculateStatementsAsync(input, reporting, ct);
        if (result.Statements is not [var statement] || statement.Unit != LessonLedger.Unit)
            throw new InvalidDataException("Core returned an unexpected set of units.");
        var trialBalance = await core.CalculateAsync(input, ct);
        return Results.Ok(new
        {
            statement.Unit, statement.ProfitAndLoss, statement.BalanceSheet, statement.CashFlow,
            Ledger = trialBalance,
            MatchesExample = ledger.MatchesExample(calculation.Entries)
        });
    }
    catch (CoreInputException exception)
    {
        var error = exception.Message;
        var separator = error.IndexOf(':');
        var lastSeparator = error.LastIndexOf(':');
        if (separator > 0 && lastSeparator > separator && error[(lastSeparator + 1)..] == LessonLedger.Unit)
        {
            var entryId = error[(separator + 1)..lastSeparator];
            if (input.Entries.Any(entry => entry.Id == entryId))
            {
                if (error[..separator] == "UNBALANCED_ENTRY")
                    return Error(422, "UNBALANCED_ENTRY", "仕訳の借方と貸方の合計が一致していません。", entryId);
                if (error[..separator] == "CASH_TRANSFER_UNBALANCED")
                    return Error(422, "CASH_TRANSFER_UNBALANCED", "資金振替に指定した明細の借方と貸方の合計を一致させてください。", entryId);
            }
        }
        return CoreUnavailable(app.Logger, exception);
    }
    catch (Exception exception) when (!ct.IsCancellationRequested &&
        exception is IOException or InvalidDataException or InvalidOperationException or
        Win32Exception or UnauthorizedAccessException or OperationCanceledException)
    {
        return CoreUnavailable(app.Logger, exception);
    }
});

await app.RunAsync();

static async Task<(T? Data, IResult? Error)> ReadJson<T>(HttpRequest request, CancellationToken ct) where T : class
{
    if (request.ContentLength > maxRequestBytes)
        return (null, RequestTooLarge());
    if (!request.HasJsonContentType())
        return (null, Error(415, "INVALID_CONTENT_TYPE", "Content-Type に application/json を指定してください。"));
    try
    {
        var data = await request.ReadFromJsonAsync<T>(ct);
        return data is null
            ? (null, Error(400, "INVALID_JSON", "入力データを確認してください。"))
            : (data, null);
    }
    catch (BadHttpRequestException exception) when (exception.StatusCode == 413)
    {
        return (null, RequestTooLarge());
    }
    catch (JsonException)
    {
        return (null, Error(400, "INVALID_JSON", "入力データの形式を確認してください。金額と回答は文字列で入力してください。"));
    }
    catch (InvalidOperationException)
    {
        return (null, Error(415, "INVALID_CONTENT_TYPE", "Content-Type の文字コードを確認してください。"));
    }
}

static IResult RequestTooLarge() => Error(413, "REQUEST_TOO_LARGE", "送信した仕訳データが大きすぎます。");

static IResult CoreUnavailable(ILogger logger, Exception exception)
{
    logger.LogError("Accounting Core calculation failed ({ErrorType}).", exception.GetType().Name);
    return Error(503, "CORE_UNAVAILABLE", "計算サービスを利用できません。時間をおいてもう一度お試しください。");
}

static IResult Error(int status, string code, string message, string? entryId = null) =>
    Results.Json(new { code, message, entryId }, statusCode: status);
