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

    // The fields as the learner knows them. A message about a field starts with its name.
    private static class Field
    {
        public static readonly Text Amount = new("金額", "Amount");
        public static readonly Text Quantity = new("数量", "Quantity");
        public static readonly Text ReceiptCost = new("受入原価", "Receipt cost");
        public static readonly Text Cost = new("取得原価", "Acquisition cost");
        public static readonly Text DisposedCost = new("除却する取得原価", "Disposed cost");
        public static readonly Text Residual = new("残存価額", "Residual value");
        public static readonly Text Life = new("耐用期間数", "Useful life");
        public static readonly Text Accumulated = new("期首の償却累計額", "Opening accumulated depreciation");
        public static readonly Text Elapsed = new("期首までに償却した期間数", "Periods depreciated before the opening balance");
        public static readonly Text Periods = new("今回の償却期間数", "Periods to depreciate");
        public static readonly Text Proceeds = new("売却代金", "Sale proceeds");
        public static readonly Text GeneralLedger = new("総勘定元帳残高", "General ledger balance");
        public static readonly Text Unit = new("単位ID", "Unit ID");
        public static readonly Text EventId = new("取引ID", "Event ID");
        public static readonly Text Item = new("明細ID", "Item ID");
        public static readonly Text Party = new("取引先ID", "Party ID");
        public static readonly Text Offset = new("相手勘定", "Offset account");
    }

    private static Text NotPositive(Text field) =>
        new($"{field.Ja}は0より大きい値を入力してください。", $"{field.En} must be greater than 0.");

    private static Text NotNegative(Text field) =>
        new($"{field.Ja}は0以上を入力してください。", $"{field.En} must be 0 or more.");

    private static Text WholeNumber(Text field, int min) =>
        new($"{field.Ja}は{min}〜1200の整数を入力してください。", $"{field.En} must be a whole number from {min} to 1200.");

    // Core's register error codes (SPEC section 11) with the messages shown to the learner. AMOUNT_NOT_POSITIVE names
    // the event's amount, so ReadCoreCode writes it.
    private static readonly Dictionary<string, Text> CoreMessages = new()
    {
        ["EVENT_FIELDS"] = new("この取引の種類では指定できない項目があります。", "This kind of event cannot have one of the fields entered."),
        ["EVENT_KIND"] = new("取引の種類を確認してください。", "Check the kind of event."),
        ["OFFSET_ACCOUNT"] = new("相手勘定には統制勘定や期首相手勘定と異なる勘定を使用してください。",
            "Use an offset account other than the control account and the opening offset account."),
        ["AMOUNT_NEGATIVE"] = NotNegative(Field.ReceiptCost),
        ["QUANTITY_NOT_POSITIVE"] = NotPositive(Field.Quantity),
        ["PROCEEDS_NEGATIVE"] = NotNegative(Field.Proceeds),
        ["RESIDUAL_NEGATIVE"] = NotNegative(Field.Residual),
        ["ACCUMULATED_NEGATIVE"] = NotNegative(Field.Accumulated),
        ["RESIDUAL_EXCEEDS_GROSS"] = new("残存価額は取得原価以下にしてください。",
            "Residual value must not exceed the acquisition cost."),
        ["LIFE_RANGE"] = WholeNumber(Field.Life, 1),
        ["ELAPSED_RANGE"] = WholeNumber(Field.Elapsed, 0),
        ["PERIODS_RANGE"] = WholeNumber(Field.Periods, 1),
        ["OPENING_DEPRECIATION"] = new("期首の残存価額、償却累計額、償却済期間と耐用期間を確認してください。",
            "Check the opening residual value, accumulated depreciation, periods depreciated and useful life."),
        ["DEPRECIATION_EXCEEDS_LIFE"] = new("償却期間数が残存する耐用期間を超えています。",
            "The periods to depreciate exceed the remaining useful life."),
        ["DISPOSAL_EXCEEDS_COST"] = new("除却する取得原価は未処分の取得原価以下にしてください。",
            "The disposed cost must not exceed the remaining acquisition cost."),
        ["DUPLICATE_DOCUMENT"] = new("取引先ごとの請求IDを重複させないでください。", "Use each invoice ID only once per party."),
        ["UNKNOWN_DOCUMENT"] = new("同じ取引先の請求IDを指定してください。先に請求を入力します。",
            "Use an invoice ID of the same party. Enter the invoice first."),
        ["SETTLEMENT_EXCEEDS_BALANCE"] = new("決済または減額が請求残高を超えています。",
            "The payment or credit exceeds the invoice balance."),
        ["ISSUE_EXCEEDS_STOCK"] = new("払出数量が現在庫を超えています。", "The quantity issued exceeds the stock on hand."),
        ["DUPLICATE_ASSET"] = new("同じ資産IDは一度だけ登録できます。", "Each asset ID can be registered only once."),
        ["UNKNOWN_ASSET"] = new("未処分の資産IDを指定してください。先に取得または期首残高を入力します。",
            "Use the ID of an asset not yet disposed of. Enter its acquisition or opening balance first.")
    };

    public static void Map(
        WebApplication app, AccountingCoreClient core, NumberCultures cultures, RateLimiter? capacity = null)
    {
        app.MapPost("/api/registers/calculate", async (HttpRequest http, CancellationToken ct) =>
        {
            http.HttpContext.Response.Headers.CacheControl = "no-store";
            if (!http.HasJsonContentType())
                return Error(415, "INVALID_CONTENT_TYPE", Messages.JsonContentType);
            RegisterRequest? request;
            try
            {
                request = await http.ReadFromJsonAsync<RegisterRequest>(ct);
            }
            catch (JsonException)
            {
                return Error(400, "INVALID_JSON", new("日付、金額、数量、期間の形式と入力項目を確認してください。",
                    "Check the format of the dates, amounts, quantities and periods, and the fields entered."));
            }
            catch (BadHttpRequestException ex) when (ex.StatusCode == 413)
            {
                return Error(413, "REQUEST_TOO_LARGE", new("送信した台帳データが大きすぎます。", "The submitted register data is too large."));
            }
            catch (InvalidOperationException)
            {
                return Error(415, "INVALID_CONTENT_TYPE", Messages.ContentTypeCharset);
            }
            if (request is null)
                return Error(400, "INVALID_JSON", new("台帳の入力データを確認してください。", "Check the submitted register data."));

            try
            {
                var culture = cultures.For(http);
                var (events, coreRequest) = ToCoreRequest(request, culture);
                using var lease = capacity is null ? null : await capacity.AcquireAsync(cancellationToken: ct);
                if (lease is { IsAcquired: false })
                    return Error(503, "CORE_BUSY", Messages.CoreBusy);

                var result = await core.CalculateRegisterAsync(coreRequest, ct);
                return Results.Ok(ToResponse(request, culture, events, result));
            }
            catch (RegisterInputException ex)
            {
                return Error(400, "INVALID_REGISTER", ex.Text, ex.EventId);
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
                return Error(503, "CORE_UNAVAILABLE", new("台帳の照合に必要な計算サービスを利用できません。",
                    "The calculation service that reconciles the register is unavailable."));
            }
        });
    }

    private static IResult Error(int status, string code, Text message, string? eventId = null) =>
        new ApiError(status, code, message, EventId: eventId);

    // Core reports `CODE:eventId`; anything else is not a register rule and stays a service failure.
    private static (Text Message, string EventId)? ReadCoreCode(string message, RegisterRequest request)
    {
        var colon = message.IndexOf(':');
        if (colon <= 0)
            return null;
        var (code, id) = (message[..colon], message[(colon + 1)..]);
        if (code != "AMOUNT_NOT_POSITIVE")
            return CoreMessages.TryGetValue(code, out var text) ? (text, id) : null;
        // The amount's name depends on what the event's amount means.
        var kind = request.Events.FirstOrDefault(row => row?.Id == id)?.Kind;
        return (NotPositive(request.Register != "assets" ? Field.Amount : kind == "dispose" ? Field.DisposedCost : Field.Cost), id);
    }

    // A number typed in the learner's culture to a canonical integer string in minor units, by string handling only.
    private static string Minor(string? value, int scale, Text field, NumberCulture culture, string? eventId = null) =>
        culture.TryRead(value, out var number) && number.IntegerDigits <= 30 && number.TryAtScale(scale, out var minor)
            ? minor
            : throw new RegisterInputException(new($"{field.Ja}は整数部30桁以内、小数部{scale}桁以内の数値を入力してください。",
                $"{field.En} must be a number with at most 30 integer digits and {scale} decimal places."), eventId);

    // A minor-unit quantity as canonical decimal text without trailing zeros; the browser writes it in the culture.
    private static string Quantity(string minor)
    {
        var digits = minor.PadLeft(QuantityScale + 1, '0');
        return (digits[..^QuantityScale] + "." + digits[^QuantityScale..]).TrimEnd('0').TrimEnd('.');
    }

    private static void Identifier(string? value, Text field, string? eventId = null)
    {
        if (string.IsNullOrWhiteSpace(value) || value.Length > 128 || value.AsSpan().Trim().Length != value.Length ||
            value.Any(char.IsControl))
            throw new RegisterInputException(new($"{field.Ja}は前後に空白のない128文字以内で入力してください。",
                $"{field.En} must be 1 to 128 characters with no space at either end."), eventId);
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
                throw new RegisterInputException(
                    new($"この取引の種類では {key} を指定できません。", $"This kind of event cannot have the {key} field."), row.Id);
        }
    }

    private static int Required(int? value, Text field, RegisterEvent row, int min = 1) =>
        value ?? throw new RegisterInputException(WholeNumber(field, min), row.Id);

    private static (RegisterEvent[] Events, SubsidiaryRegisterRequest Core) ToCoreRequest(
        RegisterRequest request, NumberCulture culture)
    {
        Identifier(request.Unit, Field.Unit);
        if (request.Scale is < 0 or > 18)
            throw new RegisterInputException(new("小数桁数は0〜18の整数を指定してください。", "The number of decimal places must be a whole number from 0 to 18."));
        if (request.Events.Count > EventLimit)
            throw new RegisterInputException(new($"入力できる取引は{EventLimit}件までです。", $"Enter at most {EventLimit} events."));
        if (request.Register == "inventory" && request.Method is not ("fifo" or "movingAverage"))
            throw new RegisterInputException(new("在庫の払出方法を指定してください。", "Choose a costing method for issues from stock."));
        if (request.Register != "inventory" && request.Method is not null)
            throw new RegisterInputException(new("払出方法は在庫台帳に指定してください。", "Only the inventory register takes a costing method."));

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
            default: throw new RegisterInputException(new("台帳の種類を確認してください。", "Check the kind of register."));
        }
        var documents = request.Register is "receivables" or "payables";
        var external = new List<ExternalBalance>();
        foreach (var (account, value) in request.GeneralLedger ?? new Dictionary<string, string>())
        {
            if (!controls.Contains(account))
                throw new RegisterInputException(new("照合対象の統制勘定を確認してください。", "Check the control accounts to reconcile."));
            external.Add(new(account, Minor(value, request.Scale, Field.GeneralLedger, culture)));
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in request.Events)
        {
            if (row is null)
                throw new RegisterInputException(new("空の取引を削除してください。", "Remove the empty events."));
            Identifier(row.Id, Field.EventId);
            Identifier(row.Item, Field.Item, row.Id);
            if (!ids.Add(row.Id))
                throw new RegisterInputException(new("取引IDを重複させないでください。", "Use each event ID only once."), row.Id);
            if (request.AsOf is DateOnly cutoff && row.Date > cutoff)
                throw new RegisterInputException(new("基準日以前の取引を入力してください。", "Enter only events on or before the as-of date."), row.Id);
        }

        // OrderBy is stable. The date orders different days, while the submitted row order breaks same-date ties.
        var events = request.Events.OrderBy(row => row.Date).ToArray();
        var seenTurnover = false;
        foreach (var row in events)
        {
            if (row.Kind != "opening")
                seenTurnover = true;
            else if (seenTurnover)
                throw new RegisterInputException(new("期首残高の行は日付と入力順で通常取引より前に置いてください。",
                    "Put the opening balance rows before the other events, both by date and in the order entered."), row.Id);
        }

        var coreEvents = events.Select(row => ToCoreEvent(request, row, culture)).ToArray();
        return (events, new(request.Register, new(request.Unit, request.Scale), accounts, coreEvents,
            request.Method, request.Register is "inventory" or "assets" ? RoundingMode.HalfAwayFromZero : null,
            documents ? request.AsOf?.DayNumber : null, external.Count > 0 ? external : null));
    }

    private static RegisterSourceEvent ToCoreEvent(RegisterRequest request, RegisterEvent row, NumberCulture culture)
    {
        string Money(string? value, Text field) => Minor(value, request.Scale, field, culture, row.Id);
        string? Offset(string fallback)
        {
            if (row.Offset is null)
                return fallback;
            Identifier(row.Offset, Field.Offset, row.Id);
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
                Identifier(row.Party, Field.Party, row.Id);
                var receivable = request.Register == "receivables";
                return plain with
                {
                    Party = row.Party, Document = row.Item, Amount = Money(row.Amount, Field.Amount), DueDay = row.Due?.DayNumber,
                    Offset = row.Kind switch
                    {
                        "opening" => null,
                        "invoice" => Offset(receivable ? "sales" : "purchases"),
                        "payment" => Offset("cash"),
                        _ => Offset(receivable ? "sales-returns" : "purchase-returns")
                    }
                };
            case ("receivables" or "payables", _):
                throw new RegisterInputException(new("補助元帳の取引の種類を確認してください。", "Check the kind of event for the subsidiary ledger."), row.Id);
            case ("inventory", "opening" or "receipt" or "issue"):
                Fields(row, row.Kind switch
                {
                    "opening" => ["quantity", "amount"],
                    "receipt" => ["quantity", "amount", "offset"],
                    _ => ["quantity", "offset"]
                });
                return plain with
                {
                    Item = row.Item, Quantity = Minor(row.Quantity, QuantityScale, Field.Quantity, culture, row.Id),
                    Amount = row.Kind == "issue" ? null : Money(row.Amount, Field.ReceiptCost),
                    Offset = row.Kind switch
                    {
                        "opening" => null, "receipt" => Offset("cash"), _ => Offset("cost-of-goods-sold")
                    }
                };
            case ("inventory", _):
                throw new RegisterInputException(new("在庫台帳の取引の種類を確認してください。", "Check the kind of event for the inventory register."), row.Id);
            case ("assets", "opening" or "acquire"):
                var opening = row.Kind == "opening";
                Fields(row, opening ? ["amount", "residual", "life", "accumulated", "periods"]
                    : ["amount", "residual", "life", "offset"]);
                return plain with
                {
                    Item = row.Item, Amount = Money(row.Amount, Field.Cost), Residual = Money(row.Residual, Field.Residual),
                    Life = Required(row.Life, Field.Life, row),
                    Accumulated = opening ? Money(row.Accumulated, Field.Accumulated) : null,
                    Periods = opening ? Required(row.Periods, Field.Elapsed, row, 0) : null,
                    Offset = opening ? null : Offset("cash")
                };
            case ("assets", "depreciate"):
                Fields(row, "periods", "offset");
                return plain with
                {
                    Item = row.Item, Periods = Required(row.Periods, Field.Periods, row),
                    Offset = Offset("depreciation-expense")
                };
            case ("assets", "dispose"):
                Fields(row, "amount", "proceeds", "offset");
                return plain with
                {
                    Item = row.Item, Amount = row.Amount is null ? null : Money(row.Amount, Field.DisposedCost),
                    Proceeds = Money(row.Proceeds, Field.Proceeds), Offset = Offset("cash")
                };
            default:
                throw new RegisterInputException(new("固定資産台帳の取引の種類を確認してください。", "Check the kind of event for the fixed asset register."), row.Id);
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
    private sealed class RegisterInputException(Text text, string? eventId = null) : Exception(text.En)
    {
        public Text Text { get; } = text;
        public string? EventId { get; } = eventId;
    }
}
