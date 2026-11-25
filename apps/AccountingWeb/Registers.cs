using System.ComponentModel;
using System.Text.Json;
using System.Threading.RateLimiting;
using Qadiff.Accounting;

internal sealed record RegisterRequest(
    string Register, string Unit, int Scale, IReadOnlyList<RegisterEvent> Events,
    string? Method = null, DateOnly? AsOf = null, IReadOnlyDictionary<string, string>? GeneralLedger = null);

internal sealed record RegisterEvent(
    string Id, DateOnly Date, string Kind, string Item, string? Party = null,
    string? Amount = null, string? Quantity = null, string? Residual = null,
    int? Life = null, int? Periods = null, string? Accumulated = null, string? Proceeds = null,
    string? Offset = null, DateOnly? Due = null);

internal static class Registers
{
    private const int EventLimit = 200;
    private const int QuantityScale = 6;
    private const string OpeningOffset = "opening-offset";
    private const string Receivables = "accounts-receivable";
    private const string Payables = "accounts-payable";
    private const string Inventory = "inventory";
    private const string AssetCost = "fixed-asset-cost";
    private const string AccumulatedDepreciation = "accumulated-depreciation";

    // Core's register error codes (SPEC section 11) with the messages shown to the learner.
    private static readonly Dictionary<string, string> CoreMessages = new()
    {
        ["EVENT_FIELDS"] = "この取引の種類では指定できない項目があります。",
        ["EVENT_KIND"] = "取引の種類を確認してください。",
        ["OFFSET_ACCOUNT"] = "相手勘定には統制勘定や期首相手勘定と異なる勘定を使用してください。",
        ["AMOUNT_NOT_POSITIVE"] = "{0}は0より大きい値を入力してください。",
        ["AMOUNT_NEGATIVE"] = "受入原価は0以上を入力してください。",
        ["QUANTITY_NOT_POSITIVE"] = "数量は0より大きい値を入力してください。",
        ["PROCEEDS_NEGATIVE"] = "売却代金は0以上を入力してください。",
        ["RESIDUAL_NEGATIVE"] = "残存価額は0以上を入力してください。",
        ["ACCUMULATED_NEGATIVE"] = "期首の償却累計額は0以上を入力してください。",
        ["RESIDUAL_EXCEEDS_GROSS"] = "残存価額は取得原価以下にしてください。",
        ["LIFE_RANGE"] = "耐用期間数は1〜1200の整数を入力してください。",
        ["ELAPSED_RANGE"] = "期首までに償却した期間数は0〜1200の整数を入力してください。",
        ["PERIODS_RANGE"] = "今回の償却期間数は1〜1200の整数を入力してください。",
        ["OPENING_DEPRECIATION"] = "期首の残存価額、償却累計額、償却済期間と耐用期間を確認してください。",
        ["DEPRECIATION_EXCEEDS_LIFE"] = "償却期間数が残存する耐用期間を超えています。",
        ["DISPOSAL_EXCEEDS_COST"] = "除却する取得原価は未処分の取得原価以下にしてください。",
        ["DUPLICATE_DOCUMENT"] = "取引先ごとの請求IDを重複させないでください。",
        ["UNKNOWN_DOCUMENT"] = "同じ取引先の請求IDを指定してください。先に請求を入力します。",
        ["SETTLEMENT_EXCEEDS_BALANCE"] = "決済または減額が請求残高を超えています。",
        ["ISSUE_EXCEEDS_STOCK"] = "払出数量が現在庫を超えています。",
        ["DUPLICATE_ASSET"] = "同じ資産IDは一度だけ登録できます。",
        ["UNKNOWN_ASSET"] = "未処分の資産IDを指定してください。先に取得または期首残高を入力します。"
    };

    public static void Map(
        WebApplication app, AccountingCoreClient core, NumberCultures cultures, RateLimiter? capacity = null)
    {
        app.MapPost("/api/registers/calculate", async (HttpRequest http, CancellationToken ct) =>
        {
            http.HttpContext.Response.Headers.CacheControl = "no-store";
            if (!http.HasJsonContentType())
                return Error(415, "INVALID_CONTENT_TYPE", "Content-Type に application/json を指定してください。");
            RegisterRequest? request;
            try
            {
                request = await http.ReadFromJsonAsync<RegisterRequest>(ct);
            }
            catch (JsonException)
            {
                return Error(400, "INVALID_JSON", "日付、金額、数量、期間の形式と入力項目を確認してください。");
            }
            catch (BadHttpRequestException ex) when (ex.StatusCode == 413)
            {
                return Error(413, "REQUEST_TOO_LARGE", "送信した台帳データが大きすぎます。");
            }
            catch (InvalidOperationException)
            {
                return Error(415, "INVALID_CONTENT_TYPE", "Content-Type の文字コードを確認してください。");
            }
            if (request is null)
                return Error(400, "INVALID_JSON", "台帳の入力データを確認してください。");

            try
            {
                var culture = cultures.For(http);
                var (events, coreRequest) = ToCoreRequest(request, culture);
                using var lease = capacity is null ? null : await capacity.AcquireAsync(cancellationToken: ct);
                if (lease is { IsAcquired: false })
                    return Error(503, "CORE_BUSY", "計算が混み合っています。少し待ってからもう一度お試しください。");

                var result = await core.CalculateRegisterAsync(coreRequest, ct);
                return Results.Ok(ToResponse(request, culture, events, result));
            }
            catch (RegisterInputException ex)
            {
                return Error(400, "INVALID_REGISTER", ex.Message, ex.EventId);
            }
            catch (CoreInputException ex) when (ReadCoreCode(ex.Message, request) is { } rejection)
            {
                return Error(400, "INVALID_REGISTER", rejection.Message, rejection.EventId);
            }
            // A Core rejection with no register message is still caused by the submitted data, not by an outage.
            catch (CoreInputException ex)
            {
                return CoreRejection.Result(ex);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && ex is IOException or
                InvalidDataException or InvalidOperationException or Win32Exception or UnauthorizedAccessException or
                OperationCanceledException or TimeoutException)
            {
                app.Logger.LogError("Accounting Core register calculation failed ({ErrorType}).", ex.GetType().Name);
                return Error(503, "CORE_UNAVAILABLE", "台帳の照合に必要な計算サービスを利用できません。");
            }
        });
    }

    private static IResult Error(int status, string code, string message, string? eventId = null) =>
        Results.Json(new { code, message, eventId }, statusCode: status);

    // Core reports `CODE:eventId`; anything else is not a register rule and stays a service failure.
    private static (string Message, string EventId)? ReadCoreCode(string message, RegisterRequest request)
    {
        var colon = message.IndexOf(':');
        if (colon <= 0 || !CoreMessages.TryGetValue(message[..colon], out var text))
            return null;
        var id = message[(colon + 1)..];
        // The amount's label depends on what the event's amount means.
        var kind = request.Events.FirstOrDefault(row => row?.Id == id)?.Kind;
        var label = request.Register != "assets" ? "金額" : kind == "dispose" ? "除却する取得原価" : "取得原価";
        return (string.Format(text, label), id);
    }

    // A number typed in the learner's culture to a canonical integer string in minor units, by string handling only.
    private static string Minor(string? value, int scale, string label, NumberCulture culture, string? eventId = null) =>
        culture.TryRead(value, out var number) && number.IntegerDigits <= 30 && number.TryAtScale(scale, out var minor)
            ? minor
            : throw new RegisterInputException($"{label}は整数部30桁以内、小数部{scale}桁以内の数値を入力してください。", eventId);

    // A minor-unit quantity as canonical decimal text without trailing zeros; the browser writes it in the culture.
    private static string Quantity(string minor)
    {
        var digits = minor.PadLeft(QuantityScale + 1, '0');
        return (digits[..^QuantityScale] + "." + digits[^QuantityScale..]).TrimEnd('0').TrimEnd('.');
    }

    private static void Identifier(string? value, string label, string? eventId = null)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 128 || value.AsSpan().Trim().Length != value.Length ||
            value.Any(char.IsControl))
            throw new RegisterInputException($"{label}は前後に空白のない128文字以内で入力してください。", eventId);
    }

    private static void Fields(RegisterEvent row, params string[] allowed)
    {
        foreach (var (key, present) in new[] {
            ("party", row.Party is not null), ("amount", row.Amount is not null), ("quantity", row.Quantity is not null),
            ("residual", row.Residual is not null), ("life", row.Life is not null), ("periods", row.Periods is not null),
            ("accumulated", row.Accumulated is not null), ("proceeds", row.Proceeds is not null),
            ("offset", row.Offset is not null), ("due", row.Due is not null)
        })
        {
            if (present && !allowed.Contains(key))
                throw new RegisterInputException($"この取引の種類では {key} を指定できません。", row.Id);
        }
    }

    private static int Required(int? value, string label, RegisterEvent row, int min = 1) =>
        value ?? throw new RegisterInputException($"{label}は{min}〜1200の整数を入力してください。", row.Id);

    private static (RegisterEvent[] Events, SubsidiaryRegisterRequest Core) ToCoreRequest(
        RegisterRequest request, NumberCulture culture)
    {
        Identifier(request.Unit, "単位ID");
        if (request.Scale is < 0 or > 18)
            throw new RegisterInputException("小数桁数は0〜18の整数を指定してください。");
        if (request.Events.Count > EventLimit)
            throw new RegisterInputException($"入力できる取引は{EventLimit}件までです。");
        if (request.Register == "inventory" && request.Method is not ("fifo" or "movingAverage"))
            throw new RegisterInputException("在庫の払出方法を指定してください。");
        if (request.Register != "inventory" && request.Method is not null)
            throw new RegisterInputException("払出方法は在庫台帳に指定してください。");

        string[] controls;
        RegisterAccounts accounts;
        switch (request.Register)
        {
            case "receivables": (controls, accounts) = ([Receivables], new(Control: Receivables, OpeningOffset: OpeningOffset)); break;
            case "payables": (controls, accounts) = ([Payables], new(Control: Payables, OpeningOffset: OpeningOffset)); break;
            case "inventory": (controls, accounts) = ([Inventory], new(Control: Inventory, OpeningOffset: OpeningOffset)); break;
            case "assets":
                (controls, accounts) = ([AssetCost, AccumulatedDepreciation], new(Cost: AssetCost,
                    Accumulated: AccumulatedDepreciation, Gain: "asset-disposal-gain", Loss: "asset-disposal-loss",
                    OpeningOffset: OpeningOffset));
                break;
            default: throw new RegisterInputException("台帳の種類を確認してください。");
        }
        var documents = request.Register is "receivables" or "payables";
        var external = new List<ExternalBalance>();
        foreach (var (account, value) in request.GeneralLedger ?? new Dictionary<string, string>())
        {
            if (!controls.Contains(account))
                throw new RegisterInputException("照合対象の統制勘定を確認してください。");
            external.Add(new(account, Minor(value, request.Scale, "総勘定元帳残高", culture)));
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in request.Events)
        {
            if (row is null)
                throw new RegisterInputException("空の取引を削除してください。");
            Identifier(row.Id, "取引ID");
            Identifier(row.Item, "明細ID", row.Id);
            if (!ids.Add(row.Id))
                throw new RegisterInputException("取引IDを重複させないでください。", row.Id);
            if (request.AsOf is DateOnly cutoff && row.Date > cutoff)
                throw new RegisterInputException("基準日以前の取引を入力してください。", row.Id);
        }

        // OrderBy is stable. The date orders different days, while the submitted row order breaks same-date ties.
        var events = request.Events.OrderBy(row => row.Date).ToArray();
        var seenTurnover = false;
        foreach (var row in events)
        {
            if (row.Kind != "opening")
                seenTurnover = true;
            else if (seenTurnover)
                throw new RegisterInputException("期首残高の行は日付と入力順で通常取引より前に置いてください。", row.Id);
        }

        var coreEvents = events.Select(row => ToCoreEvent(request, row, culture)).ToArray();
        return (events, new(request.Register, new(request.Unit, request.Scale), accounts, coreEvents,
            request.Method, request.Register is "inventory" or "assets" ? RoundingMode.HalfAwayFromZero : null,
            documents ? request.AsOf?.DayNumber : null, external.Count > 0 ? external : null));
    }

    private static RegisterSourceEvent ToCoreEvent(RegisterRequest request, RegisterEvent row, NumberCulture culture)
    {
        string Money(string? value, string label) => Minor(value, request.Scale, label, culture, row.Id);
        string? Offset(string fallback)
        {
            if (row.Offset is null)
                return fallback;
            Identifier(row.Offset, "相手勘定", row.Id);
            return row.Offset;
        }

        var plain = new RegisterSourceEvent(row.Id, row.Kind);
        switch (request.Register, row.Kind)
        {
            case ("receivables" or "payables", "opening" or "invoice" or "payment" or "credit"):
                Fields(row, row.Kind switch
                {
                    "opening" => ["party", "amount", "due"],
                    "invoice" => ["party", "amount", "due", "offset"],
                    _ => ["party", "amount", "offset"]
                });
                Identifier(row.Party, "取引先ID", row.Id);
                var receivable = request.Register == "receivables";
                return plain with
                {
                    Party = row.Party, Document = row.Item, Amount = Money(row.Amount, "金額"), DueDay = row.Due?.DayNumber,
                    Offset = row.Kind switch
                    {
                        "opening" => null,
                        "invoice" => Offset(receivable ? "sales" : "purchases"),
                        "payment" => Offset("cash"),
                        _ => Offset(receivable ? "sales-returns" : "purchase-returns")
                    }
                };
            case ("receivables" or "payables", _):
                throw new RegisterInputException("補助元帳の取引の種類を確認してください。", row.Id);
            case ("inventory", "opening" or "receipt" or "issue"):
                Fields(row, row.Kind switch
                {
                    "opening" => ["quantity", "amount"],
                    "receipt" => ["quantity", "amount", "offset"],
                    _ => ["quantity", "offset"]
                });
                return plain with
                {
                    Item = row.Item, Quantity = Minor(row.Quantity, QuantityScale, "数量", culture, row.Id),
                    Amount = row.Kind == "issue" ? null : Money(row.Amount, "受入原価"),
                    Offset = row.Kind switch
                    {
                        "opening" => null, "receipt" => Offset("cash"), _ => Offset("cost-of-goods-sold")
                    }
                };
            case ("inventory", _):
                throw new RegisterInputException("在庫台帳の取引の種類を確認してください。", row.Id);
            case ("assets", "opening" or "acquire"):
                var opening = row.Kind == "opening";
                Fields(row, opening ? ["amount", "residual", "life", "accumulated", "periods"]
                    : ["amount", "residual", "life", "offset"]);
                return plain with
                {
                    Item = row.Item, Amount = Money(row.Amount, "取得原価"), Residual = Money(row.Residual, "残存価額"),
                    Life = Required(row.Life, "耐用期間数", row),
                    Accumulated = opening ? Money(row.Accumulated, "期首の償却累計額") : null,
                    Periods = opening ? Required(row.Periods, "期首までに償却した期間数", row, 0) : null,
                    Offset = opening ? null : Offset("cash")
                };
            case ("assets", "depreciate"):
                Fields(row, "periods", "offset");
                return plain with
                {
                    Item = row.Item, Periods = Required(row.Periods, "今回の償却期間数", row),
                    Offset = Offset("depreciation-expense")
                };
            case ("assets", "dispose"):
                Fields(row, "amount", "proceeds", "offset");
                return plain with
                {
                    Item = row.Item, Amount = row.Amount is null ? null : Money(row.Amount, "除却する取得原価"),
                    Proceeds = Money(row.Proceeds, "売却代金"), Offset = Offset("cash")
                };
            default:
                throw new RegisterInputException("固定資産台帳の取引の種類を確認してください。", row.Id);
        }
    }

    // Maps Core's result onto the shape the page reads and attaches the source dates by event id and item. The
    // source rows are echoed as typed, with the number culture they were read in.
    private static object ToResponse(
        RegisterRequest request, NumberCulture culture, RegisterEvent[] events, RegisterResult result)
    {
        var date = events.ToDictionary(row => row.Id, row => row.Date, StringComparer.Ordinal);
        var openedOn = new Dictionary<string, DateOnly>(StringComparer.Ordinal);
        foreach (var row in events)
        {
            openedOn.TryAdd(row.Item, row.Date);
        }
        // Core's result is untrusted: an unknown id or a missing value is a service failure (InvalidDataException).
        DateOnly Date(string id) => date.TryGetValue(id, out var day) ? day : throw new InvalidDataException("Core result named an unknown event.");
        T Need<T>(T? value) where T : class => value ?? throw new InvalidDataException("Core result omitted a required value.");
        DateOnly? Day(int? day)
        {
            try { return day is int n ? DateOnly.FromDayNumber(n) : null; }
            catch (ArgumentOutOfRangeException ex) { throw new InvalidDataException("Core result has an invalid day.", ex); }
        }
        Lot[]? Lots(IReadOnlyList<RegisterLot>? lots) =>
            lots?.Select(lot => new Lot(lot.Receipt, Quantity(lot.Quantity), lot.Amount)).ToArray();

        object[] movements, balances;
        switch (request.Register)
        {
            case "inventory":
                movements = result.Movements.Select(m => (object)new
                {
                    m.Id, Date = Date(m.Id), m.Kind, m.Item, Quantity = Quantity(Need(m.Quantity)), m.Amount,
                    BalanceQuantity = Quantity(Need(m.BalanceQuantity)), m.BalanceAmount, Allocations = Lots(m.Allocations)
                }).ToArray();
                balances = result.Balances.Select(b => (object)new
                {
                    b.Item, Quantity = Quantity(Need(b.Quantity)), b.Amount, Layers = Lots(b.Layers)
                }).ToArray();
                break;
            case "assets":
                movements = result.Movements.Select(m => (object)new
                {
                    m.Id, Date = Date(m.Id), m.Kind, m.Item, m.Gross, m.Accumulated, m.BookValue, m.Elapsed,
                    m.Depreciation, m.DisposedCost, m.DisposedAccumulated, m.Proceeds, m.GainOrLoss
                }).ToArray();
                balances = result.Balances.Select(b => (object)new
                {
                    b.Item, OpenedOn = openedOn.TryGetValue(Need(b.Item), out var opened) ? opened : throw new InvalidDataException("Core result named an unknown item."), b.Gross, b.Accumulated, b.BookValue, b.Residual, b.Life,
                    b.Elapsed, b.Disposed
                }).ToArray();
                break;
            default:
                movements = result.Movements.Select(m => (object)new
                {
                    m.Id, Date = Date(m.Id), m.Kind, m.Party, Item = m.Document, m.Amount, m.Balance
                }).ToArray();
                balances = result.Balances.Select(b => (object)new
                {
                    b.Party, b.Balance, Documents = Need(b.Documents).Select(d => new
                    {
                        Id = d.Document, Due = Day(d.DueDay), d.Original, d.Balance,
                        d.OverdueDays
                    }).ToArray()
                }).ToArray();
                break;
        }
        return new
        {
            request.Register, request.Unit, request.Scale, request.Method, request.AsOf, NumberCulture = culture.Name,
            Balances = balances, Movements = movements,
            Reconciliation = result.Reconciliation.Select(row => new
            {
                row.Account, row.Detail, DraftGl = row.Ledger, DraftDifference = row.LedgerDifference,
                DraftMatches = row.LedgerMatches, ExternalGl = row.External, row.ExternalDifference, row.ExternalMatches
            }).ToArray(),
            Source = request.Events,
            Drafts = result.Entries.Select(entry => new { entry.Id, Date = Date(entry.Id), entry.Postings }).ToArray(),
            result.Opening, result.Ledger
        };
    }

    private sealed record Lot(string? ReceiptId, string Quantity, string Amount);
    private sealed class RegisterInputException(string message, string? eventId = null) : Exception(message)
    {
        public string? EventId { get; } = eventId;
    }
}
