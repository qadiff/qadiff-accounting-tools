using System.ComponentModel;
using System.Net;
using System.Text;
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
    json.Converters.Add(new JsonStringEnumConverter<RoundingMode>(JsonNamingPolicy.CamelCase, allowIntegerValues: false));
});

var executable = builder.Configuration["ACCOUNTING_CORE_BIN"];
if (string.IsNullOrWhiteSpace(executable))
    executable = builder.Configuration["Accounting:CoreExecutable"];
if (string.IsNullOrWhiteSpace(executable))
    throw new InvalidOperationException("Set ACCOUNTING_CORE_BIN or Accounting:CoreExecutable to the Accounting Core executable.");
var timeoutSeconds = builder.Configuration.GetValue("Accounting:CoreTimeoutSeconds", 30);
if (timeoutSeconds is < 1 or > 600)
    throw new InvalidOperationException("Accounting:CoreTimeoutSeconds must be between 1 and 600.");
var core = new AccountingCoreClient(executable, TimeSpan.FromSeconds(timeoutSeconds));
var numberCultures = new NumberCultures(builder.Configuration);
var messageLanguages = new MessageLanguages(builder.Configuration);
builder.Services.AddSingleton(messageLanguages);

var app = builder.Build();
var json = app.Services.GetRequiredService<IOptions<JsonOptions>>().Value.SerializerOptions;
using var roundingSettings = new RoundingSettingsStore(app.Configuration, json);
var root = app.Environment.ContentRootPath;
// The lessons in each language: the same data, with the English texts from translations/en. Everything that is
// calculated uses the Japanese lessons; the English ones only carry the English text.
var english = new LessonTranslation(root);
var curricula = new Dictionary<MessageLanguage, Curriculum>
{
    [MessageLanguage.Japanese] = Curriculum.Load(root, json),
    [MessageLanguage.English] = Curriculum.Load(root, json, english)
};
var lessons = curricula[MessageLanguage.Japanese].Lessons.Select(PeriodClosing.AddRetainedAccount).ToArray();
// The English lessons get the accounts the host added to the Japanese ones, named as the lessons name them.
var englishLessons = curricula[MessageLanguage.English].Lessons.Zip(lessons, (en, ja) => en with
{
    Accounts = [.. en.Accounts,
        .. ja.Accounts.Skip(en.Accounts.Count).Select(account => account with { Name = english.Term(account.Name) })]
}).ToArray();
if (!englishLessons.Select(lesson => lesson.Id).SequenceEqual(lessons.Select(lesson => lesson.Id)))
    throw new InvalidDataException("The English lessons are not the Japanese lessons in the same order.");
english.Verify();
var lessonsIn = new Dictionary<MessageLanguage, Lesson[]>
{
    [MessageLanguage.Japanese] = lessons, [MessageLanguage.English] = englishLessons
};
var catalogs = lessonsIn.ToDictionary(pair => pair.Key, pair => pair.Value.Index().Select(item => new
{
    item.Item.Id, item.Item.Grade, item.Item.Category, item.Item.Title, item.Item.Description,
    item.Item.Accounts, item.Item.Opening, item.Item.Entries, item.Item.Guide, item.Item.Source, item.Item.TopicIds,
    item.Item.AdjustmentEntryIds, item.Item.BreakEven, item.Item.SourceTables, item.Item.Allowance,
    ClosingAccount = PeriodClosing.DefaultAccount(lessons[item.Index]),
    Questions = item.Item.Questions?.Select(question => new
    {
        question.Id, question.Prompt, question.Unit, question.Options
    }).ToArray()
}).ToArray());
// The pages' own text in English, for /message-language.js; the pages are written in Japanese.
var pageTexts = new Dictionary<MessageLanguage, IReadOnlyDictionary<string, string>>
{
    [MessageLanguage.Japanese] = new Dictionary<string, string>(),
    [MessageLanguage.English] = english.PageTexts
};
var ledgers = lessons.ToDictionary(lesson => lesson.Id, lesson => new LessonLedger(lesson), StringComparer.Ordinal);
var breakEvenTables = new SingleFlight<string, CostVolumeProfitResult>();
using var coreCapacity = new ConcurrencyLimiter(new ConcurrencyLimiterOptions
{
    PermitLimit = 2,
    QueueLimit = 16,
    QueueProcessingOrder = QueueProcessingOrder.OldestFirst
});

var worksheets = lessons.Index().Where(item => item.Item.Questions is { Count: > 0 }).ToDictionary(
    item => item.Item.Id,
    item => new Worksheet(lessonsIn.ToDictionary(pair => pair.Key, pair => pair.Value[item.Index]), ledgers[item.Item.Id],
        core, coreCapacity),
    StringComparer.Ordinal);

app.UseResponseCompression();
app.UseDefaultFiles();
app.UseStaticFiles();
// A page sends the number culture it showed. If the host no longer offers it, the page reloads rather than have its
// numbers read in another culture.
app.Use(async (context, next) =>
{
    if (numberCultures.HasUnknownHeader(context.Request))
        await Error(409, "UNKNOWN_NUMBER_CULTURE", Messages.UnknownNumberCulture).ExecuteAsync(context);
    else
        await next(context);
});
Registers.Map(app, core, numberCultures, coreCapacity);
app.MapGet("/health", () => Results.Ok());
var noStoreApi = app.MapGroup("/api").AddEndpointFilter(async (context, next) =>
{
    context.HttpContext.Response.Headers.CacheControl = "no-store";
    return await next(context);
});
noStoreApi.MapGet("/lessons", (HttpRequest request) => Results.Ok(catalogs[messageLanguages.For(request)]));
var edition = new Text("2026年度", "FY2026");
noStoreApi.MapGet("/coverage", (HttpRequest request) =>
{
    var language = messageLanguages.For(request);
    return Results.Ok(new
    {
        Edition = edition.In(language),
        SourceUrl = "https://www.kentei.ne.jp/bookkeeping/exam-list",
        LessonCount = lessons.Length,
        curricula[language].Topics
    });
});
// The learner's number culture with the symbols the host reads, so the browser writes numbers the same way, and the
// learner's message language. The pages import them as modules, so they are known before their scripts run.
noStoreApi.MapGet("/culture", (HttpRequest request) => Results.Ok(numberCultures.Describe(request)));
app.MapGet("/number-culture.js", (HttpContext context) =>
    Module(context, ("culture", numberCultures.Describe(context.Request))));
app.MapGet("/message-language.js", (HttpContext context) => Module(context,
    ("language", messageLanguages.Describe(context.Request)),
    ("dictionary", pageTexts[messageLanguages.For(context.Request)])));
noStoreApi.MapGet("/settings/rounding", () => Results.Ok(roundingSettings.Current));
noStoreApi.MapPut("/settings/rounding", async (HttpContext context, HttpRequest request, CancellationToken ct) =>
{
    // The setting is shared by every learner's grading and this prototype has no accounts: only this computer may change
    // it. The Host must name this computer too, so a page that rebinds its own domain to 127.0.0.1 cannot change it.
    if (context.Connection.RemoteIpAddress is not { } remote || !IPAddress.IsLoopback(remote) || !IsLocalHost(request.Host))
        return Error(403, "SETTINGS_LOCAL_ONLY", Messages.SettingsLocalOnly);
    var (update, invalid) = await ReadJson<RoundingSettingsUpdate>(request, ct);
    if (invalid is not null)
        return invalid;
    if (!RoundingSettings.IsValid(update!.Mode, update.Scale, update.Basis))
        return Error(400, "INVALID_ROUNDING_SETTINGS", Messages.InvalidRoundingSettings);

    try
    {
        return Results.Ok(await roundingSettings.SaveAsync(update, ct));
    }
    catch (Exception exception) when (!ct.IsCancellationRequested &&
        exception is IOException or UnauthorizedAccessException or OverflowException)
    {
        app.Logger.LogError("Could not save rounding settings ({ErrorType}).", exception.GetType().Name);
        return Error(503, "SETTINGS_UNAVAILABLE", Messages.SettingsUnavailable);
    }
});
noStoreApi.MapPost("/rates/calculate", async (HttpRequest request, CancellationToken ct) =>
{
    var (calculation, invalid) = await ReadJson<RateCalculationRequest>(request, ct);
    return invalid ?? await RunRate(
        calculation!, numberCultures.For(request), roundingSettings.Current, null, lessonData: false, ct);
});
noStoreApi.MapGet("/rates/exercises", (HttpRequest request) =>
    Results.Ok(Rates.Exercises.Select(exercise => exercise.In(messageLanguages.For(request)))));
noStoreApi.MapPost("/rates/exercises/{id}/check", async (string id, HttpRequest request, CancellationToken ct) =>
{
    var exercise = Rates.Exercises.FirstOrDefault(candidate => candidate.Id == id);
    if (exercise is null)
        return Error(404, "UNKNOWN_RATE_EXERCISE", Messages.UnknownRateExercise);

    var (submission, invalid) = await ReadJson<RateExerciseSubmission>(request, ct);
    if (invalid is not null)
        return invalid;

    var settings = roundingSettings.Current;
    if (submission!.Revision != settings.Revision)
        return Error(409, "SETTINGS_CHANGED", Messages.SettingsChanged);
    if (!numberCultures.For(request).TryRead(submission.Answer, out var answer))
        return Error(400, "INVALID_ANSWER", Messages.InvalidRateAnswer);
    return await RunRate(new RateCalculationRequest(exercise.Amounts, exercise.Percentage), NumberCulture.Canonical,
        settings, answer, lessonData: true, ct);
});
app.MapPost("/api/lessons/{lessonId}/answers", async (string lessonId, HttpRequest request, CancellationToken ct) =>
{
    if (!worksheets.TryGetValue(lessonId, out var sheet))
        return Error(404, "UNKNOWN_WORKSHEET", Messages.UnknownWorksheet);
    var (submission, invalid) = await ReadJson<WorksheetSubmission>(request, ct);
    if (invalid is not null)
        return invalid;
    try
    {
        return Results.Ok(new { Answers = await sheet.CheckAsync(
            submission!.Answers, numberCultures.For(request), messageLanguages.For(request), ct) });
    }
    catch (DraftInputException exception)
    {
        return Error(400, exception.Code, exception.Text);
    }
    catch (CoreBusyException)
    {
        return Error(503, "CORE_BUSY", Messages.CoreBusy);
    }
    catch (Exception exception) when (!ct.IsCancellationRequested &&
        exception is CoreInputException or IOException or InvalidDataException or InvalidOperationException or
        Win32Exception or UnauthorizedAccessException or OperationCanceledException or TimeoutException)
    {
        return CoreFailure(app.Logger, exception);
    }
});
app.MapPost("/api/journal/totals", async (HttpRequest request, CancellationToken ct) =>
{
    var (totals, invalid) = await ReadJson<JournalTotalsRequest>(request, ct);
    if (invalid is not null)
        return invalid;
    if (!ledgers.TryGetValue(totals!.LessonId, out var ledger))
        return Error(404, "UNKNOWN_LESSON", Messages.UnknownLesson);
    IReadOnlyList<JournalEntry> entries;
    IReadOnlyList<string> incomplete;
    try
    {
        var drafts = LessonLedger.ReadAmounts(totals.Entries, numberCultures.For(request));
        (entries, incomplete) = ledger.PrepareDraftTotals(drafts);
    }
    catch (DraftInputException exception)
    {
        return Error(400, exception.Code, exception.Text, exception.EntryId);
    }

    if (entries.Count == 0)
        return Results.Ok(new { Totals = Array.Empty<object>(), Incomplete = incomplete });
    using var lease = await coreCapacity.AcquireAsync(cancellationToken: ct);
    if (!lease.IsAcquired)
        return Error(503, "CORE_BUSY", Messages.CoreBusy);
    try
    {
        var all = await core.CalculateEntryTotalsAsync(LessonLedger.Units, entries, ct);
        return Results.Ok(new
        {
            Totals = all.Totals.Where(total => total.Unit == LessonLedger.Unit)
                .Select(total => new { total.Entry, total.Debit, total.Credit, total.Balanced }).ToArray(),
            Incomplete = incomplete
        });
    }
    catch (Exception exception) when (!ct.IsCancellationRequested &&
        exception is CoreInputException or IOException or InvalidDataException or InvalidOperationException or
        Win32Exception or UnauthorizedAccessException or OperationCanceledException or TimeoutException)
    {
        return CoreFailure(app.Logger, exception);
    }
});
app.MapGet("/api/lessons/{lessonId}/break-even", async (string lessonId, CancellationToken ct) =>
{
    if (lessons.FirstOrDefault(lesson => lesson.Id == lessonId)?.BreakEven is not { } chart)
        return Error(404, "UNKNOWN_BREAK_EVEN", Messages.UnknownBreakEven);
    try
    {
        // The table is constant per lesson: one Core call, shared by concurrent requests and kept after a success.
        return Results.Ok(await breakEvenTables.GetAsync(lessonId, async () =>
        {
            using var lease = await coreCapacity.AcquireAsync();
            if (!lease.IsAcquired)
                throw new CoreBusyException();
            return await CoreRejection.OnLessonData(core.CalculateCostVolumeProfitAsync(chart.Price, chart.VariableCost,
                chart.FixedCost, chart.MaxQuantity, new RoundingRule(RoundingMode.HalfAwayFromZero, 4)));
        }, ct));
    }
    catch (CoreBusyException)
    {
        return Error(503, "CORE_BUSY", Messages.CoreBusy);
    }
    catch (Exception exception) when (!ct.IsCancellationRequested &&
        exception is CoreInputException or IOException or InvalidDataException or InvalidOperationException or
        Win32Exception or UnauthorizedAccessException or OperationCanceledException or TimeoutException)
    {
        return CoreFailure(app.Logger, exception);
    }
});
app.MapPost("/api/calculate", (HttpRequest request, CancellationToken ct) => RunBook(request, BookOperation.Statements, ct));
app.MapPost("/api/close-period", (HttpRequest request, CancellationToken ct) => RunBook(request, BookOperation.Closing, ct));
app.MapPost("/api/adjust-allowance", (HttpRequest request, CancellationToken ct) => RunBook(request, BookOperation.Allowance, ct));

await app.RunAsync();

async Task<IResult> RunBook(HttpRequest request, BookOperation operation, CancellationToken ct)
{
    var (calculation, invalid) = await ReadJson<CalculationRequest>(request, ct);
    if (invalid is not null)
        return invalid;
    if (!ledgers.TryGetValue(calculation!.LessonId, out var ledger))
        return Error(404, "UNKNOWN_LESSON", Messages.UnknownLesson);
    var culture = numberCultures.For(request);
    calculation = calculation with { Entries = LessonLedger.ReadAmounts(calculation.Entries, culture) };

    AccountingInput input;
    StatementReporting reporting;
    try
    {
        (input, reporting) = ledger.Prepare(calculation.Entries, calculation.Opening);
    }
    catch (DraftInputException exception)
    {
        return Error(400, exception.Code, exception.Text, exception.EntryId);
    }
    if (operation == BookOperation.Closing && !PeriodClosing.IsClosingAccount(reporting, calculation.ClosingAccount))
        return Error(400, "INVALID_CLOSING_ACCOUNT", Messages.InvalidClosingAccount);
    DecimalText rate = default;
    if (operation == BookOperation.Allowance)
    {
        if (ledger.Allowance is null)
            return Error(400, "UNSUPPORTED_ALLOWANCE", Messages.UnsupportedAllowance);
        if (!AllowanceAdjustment.TryRate(calculation.AllowanceRate, culture, out rate))
            return Error(400, "INVALID_ALLOWANCE_RATE", Messages.InvalidAllowanceRate);
    }

    using var lease = await coreCapacity.AcquireAsync(cancellationToken: ct);
    if (!lease.IsAcquired)
        return Error(503, "CORE_BUSY", Messages.CoreBusy);
    try
    {
        if (operation == BookOperation.Allowance)
        {
            return Results.Ok(await AllowanceAdjustment.CalculateAsync(core, ledger.Allowance!, input, reporting,
                rate, roundingSettings.Current, messageLanguages.For(request), ct));
        }

        // Core computes every amount of the books: statements, trial balance, worksheet, ledgers and entry totals.
        var adjusting = calculation.Entries.Where(entry => entry!.IsAdjustment).Select(entry => entry!.Id).ToArray();
        var book = await core.CalculateWorksheetAsync(input, reporting, adjusting, ct);
        if (book.Statements is not [var statement] || statement.Unit != LessonLedger.Unit ||
            book.Worksheets is not [var sheet] || sheet.Unit != LessonLedger.Unit)
            throw new InvalidDataException("Core returned an unexpected set of units.");
        if (operation == BookOperation.Closing)
            return Results.Ok(await PeriodClosing.CalculateAsync(core, calculation, input, reporting, statement, book, sheet, ct));
        return Results.Ok(new
        {
            statement.Unit, statement.ProfitAndLoss, statement.BalanceSheet, statement.CashFlow,
            book.Ledger,
            MatchesExample = calculation.Opening is null && await ledger.MatchesExampleAsync(core, calculation.Entries, ct),
            Worksheet = sheet,
            book.AccountLedgers,
            book.EntryTotals
        });
    }
    catch (DraftInputException exception)
    {
        return Error(400, exception.Code, exception.Text, exception.EntryId);
    }
    catch (CoreInputException exception)
    {
        var error = exception.Message;
        if (error == $"UNBALANCED_OPENING:{LessonLedger.Unit}")
            return Error(422, "UNBALANCED_OPENING", Messages.UnbalancedOpening);
        var separator = error.IndexOf(':');
        var lastSeparator = error.LastIndexOf(':');
        if (separator > 0 && lastSeparator > separator && error[(lastSeparator + 1)..] == LessonLedger.Unit)
        {
            var entryId = error[(separator + 1)..lastSeparator];
            if (input.Entries.Any(entry => entry.Id == entryId))
            {
                if (error[..separator] == "UNBALANCED_ENTRY")
                    return Error(422, "UNBALANCED_ENTRY", Messages.UnbalancedEntry, entryId);
                if (error[..separator] == "CASH_TRANSFER_UNBALANCED")
                    return Error(422, "CASH_TRANSFER_UNBALANCED", Messages.UnbalancedCashTransfer, entryId);
            }
        }
        return CoreFailure(app.Logger, exception);
    }
    catch (Exception exception) when (!ct.IsCancellationRequested &&
        exception is IOException or InvalidDataException or InvalidOperationException or
        Win32Exception or UnauthorizedAccessException or OperationCanceledException or TimeoutException)
    {
        return CoreFailure(app.Logger, exception);
    }
}

async Task<IResult> RunRate(RateCalculationRequest request, NumberCulture culture, RoundingSettings settings,
    DecimalText? answer, bool lessonData, CancellationToken ct)
{
    RatePlan plan;
    try
    {
        plan = Rates.Prepare(request, culture);
    }
    catch (DraftInputException exception)
    {
        return Error(400, exception.Code, exception.Text);
    }

    using var lease = await coreCapacity.AcquireAsync(cancellationToken: ct);
    if (!lease.IsAcquired)
        return Error(503, "CORE_BUSY", Messages.CoreBusy);
    try
    {
        // An exercise's amounts are the app's own data: Core rejecting them is a defect in the exercise (503).
        var result = Rates.CalculateAsync(core, plan, settings, answer, ct);
        return Results.Ok(await (lessonData ? CoreRejection.OnLessonData(result) : result));
    }
    catch (Exception exception) when (!ct.IsCancellationRequested &&
        exception is CoreInputException or IOException or InvalidDataException or InvalidOperationException or
        Win32Exception or UnauthorizedAccessException or OperationCanceledException or TimeoutException)
    {
        return CoreFailure(app.Logger, exception);
    }
}

// A module that exports values. It follows the learner's cookies, so it is never cached.
IResult Module(HttpContext context, params (string Name, object Value)[] exports)
{
    context.Response.Headers.CacheControl = "no-store";
    return Results.Text(string.Concat(exports.Select(item =>
        $"export const {item.Name} = {JsonSerializer.Serialize(item.Value, json)};\n")), "text/javascript", Encoding.UTF8);
}

static async Task<(T? Data, IResult? Error)> ReadJson<T>(HttpRequest request, CancellationToken ct) where T : class
{
    if (request.ContentLength > maxRequestBytes)
        return (null, RequestTooLarge());
    if (!request.HasJsonContentType())
        return (null, Error(415, "INVALID_CONTENT_TYPE", Messages.JsonContentType));
    try
    {
        var data = await request.ReadFromJsonAsync<T>(ct);
        return data is null
            ? (null, Error(400, "INVALID_JSON", Messages.MissingData))
            : (data, null);
    }
    catch (BadHttpRequestException exception) when (exception.StatusCode == 413)
    {
        return (null, RequestTooLarge());
    }
    catch (JsonException)
    {
        return (null, Error(400, "INVALID_JSON", Messages.InvalidJson));
    }
    catch (InvalidOperationException)
    {
        return (null, Error(415, "INVALID_CONTENT_TYPE", Messages.ContentTypeCharset));
    }
}

static bool IsLocalHost(HostString host) =>
    host.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host.Host is "127.0.0.1" or "[::1]";

static IResult RequestTooLarge() => Error(413, "REQUEST_TOO_LARGE", Messages.JournalTooLarge);

// A rejection (CoreInputException) is caused by the submitted data and is the caller's to fix: 422.
// Transport failures, timeouts and malformed responses are an outage: 503.
static IResult CoreFailure(ILogger logger, Exception exception)
{
    if (exception is CoreInputException rejection)
        return CoreRejection.Result(rejection);
    // A rejection of the app's own lesson data (CoreRejection.OnLessonData) is a defect to fix, and Core's message
    // names only lesson data, so it is logged in full. Other failures log their type only.
    if (exception.InnerException is CoreInputException lessonData)
        logger.LogError("Accounting Core rejected lesson data: {CoreMessage}", lessonData.Message);
    else
        logger.LogError("Accounting Core calculation failed ({ErrorType}).", exception.GetType().Name);
    return Error(503, "CORE_UNAVAILABLE", Messages.CoreUnavailable);
}

static IResult Error(int status, string code, Text message, string? entryId = null) =>
    new ApiError(status, code, message, entryId);

internal enum BookOperation { Statements, Closing, Allowance }
