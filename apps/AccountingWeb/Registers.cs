using System.ComponentModel;
using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;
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

internal static partial class Registers
{
    private const int EventLimit = 200;
    private const string OpeningOffset = "opening-offset";
    private const string Receivables = "accounts-receivable";
    private const string Payables = "accounts-payable";
    private const string Inventory = "inventory";
    private const string AssetCost = "fixed-asset-cost";
    private const string AccumulatedDepreciation = "accumulated-depreciation";

    public static void Map(WebApplication app, AccountingCoreClient core, RateLimiter? capacity = null)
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
                var ledger = new DraftLedger(request);
                var details = request.Register switch
                {
                    "receivables" => BuildSubledger(ledger, receivable: true),
                    "payables" => BuildSubledger(ledger, receivable: false),
                    "inventory" => BuildInventory(ledger),
                    "assets" => BuildAssets(ledger),
                    _ => throw new RegisterInputException("台帳の種類を確認してください。")
                };
                using var lease = capacity is null ? null : await capacity.AcquireAsync(cancellationToken: ct);
                if (lease is { IsAcquired: false })
                    return Error(503, "CORE_BUSY", "計算が混み合っています。少し待ってからもう一度お試しください。");

                var input = ledger.Input;
                var trialBalance = await core.CalculateAsync(input, ct);
                var reconciliation = details.Controls.Select(control =>
                {
                    var row = trialBalance.Rows.SingleOrDefault(row => row.Account == control.Account && row.Unit == request.Unit);
                    var closing = row is null ? BigInteger.Zero : BigInteger.Parse(row.Closing, CultureInfo.InvariantCulture);
                    var detail = control.Balance;
                    BigInteger? external = ledger.GeneralLedger.TryGetValue(control.Account, out var amount) ? amount : null;
                    return new
                    {
                        control.Account, Detail = Canonical(detail), DraftGl = Canonical(closing),
                        DraftDifference = Canonical(closing - detail), DraftMatches = closing == detail,
                        ExternalGl = external is null ? null : Canonical(external.Value),
                        ExternalDifference = external is null ? null : Canonical(external.Value - detail),
                        ExternalMatches = external is null ? (bool?)null : external.Value == detail
                    };
                }).ToArray();
                return Results.Ok(new
                {
                    request.Register, request.Unit, request.Scale, request.Method, request.AsOf,
                    details.Balances, details.Movements, Reconciliation = reconciliation,
                    Source = request.Events, Drafts = ledger.Drafts, Opening = input.Opening, Ledger = trialBalance
                });
            }
            catch (RegisterInputException ex)
            {
                return Error(400, "INVALID_REGISTER", ex.Message, ex.EventId);
            }
            catch (Exception ex) when (!ct.IsCancellationRequested && ex is CoreInputException or IOException or
                InvalidDataException or InvalidOperationException or Win32Exception or UnauthorizedAccessException or
                OperationCanceledException or TimeoutException or FormatException)
            {
                app.Logger.LogError("Accounting Core register calculation failed ({ErrorType}).", ex.GetType().Name);
                return Error(503, "CORE_UNAVAILABLE", "台帳の照合に必要な計算サービスを利用できません。");
            }
        });
    }

    private static IResult Error(int status, string code, string message, string? eventId = null) =>
        Results.Json(new { code, message, eventId }, statusCode: status);

    [GeneratedRegex(@"\A(-?)([0-9]{1,30})(?:\.([0-9]{1,18}))?\z", RegexOptions.CultureInvariant)]
    private static partial Regex NumberPattern();

    private static BigInteger Parse(string? value, int scale, string label, string? eventId = null)
    {
        var match = NumberPattern().Match(value ?? "");
        var fraction = match.Groups[3].Value;
        if (!match.Success || fraction.Length > scale)
            throw new RegisterInputException($"{label}は整数部30桁以内、小数部{scale}桁以内の数値を入力してください。", eventId);
        var unsigned = BigInteger.Parse(match.Groups[2].Value + fraction.PadRight(scale, '0'), CultureInfo.InvariantCulture);
        return match.Groups[1].Length == 0 ? unsigned : -unsigned;
    }

    private static string Canonical(BigInteger amount) => amount.ToString(CultureInfo.InvariantCulture);

    private static BigInteger RoundRatio(BigInteger total, BigInteger part, BigInteger whole)
    {
        var result = BigInteger.DivRem(total * part, whole, out var remainder);
        return 2 * remainder >= whole ? result + 1 : result;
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

    private static int Periods(int? value, string label, RegisterEvent row, bool allowZero = false)
    {
        if (value is null || value < (allowZero ? 0 : 1) || value > 1200)
            throw new RegisterInputException($"{label}は{(allowZero ? 0 : 1)}〜1200の整数を入力してください。", row.Id);
        return value.Value;
    }

    private sealed class DraftLedger
    {
        private readonly Dictionary<string, BigInteger> opening = new(StringComparer.Ordinal);
        public List<DatedDraft> Drafts { get; } = [];
        public RegisterEvent[] Events { get; }
        public RegisterRequest Request { get; }
        public Dictionary<string, BigInteger> GeneralLedger { get; } = new(StringComparer.Ordinal);
        private string[] Controls { get; }

        public DraftLedger(RegisterRequest request)
        {
            Request = request;
            Identifier(request.Unit, "単位ID");
            if (request.Scale is < 0 or > 18)
                throw new RegisterInputException("小数桁数は0〜18の整数を指定してください。");
            if (request.Events.Count > EventLimit)
                throw new RegisterInputException($"入力できる取引は{EventLimit}件までです。");
            if (request.Register == "inventory" && request.Method is not ("fifo" or "movingAverage"))
                throw new RegisterInputException("在庫の払出方法を指定してください。");
            if (request.Register != "inventory" && request.Method is not null)
                throw new RegisterInputException("払出方法は在庫台帳に指定してください。");

            Controls = request.Register switch
            {
                "receivables" => [Receivables],
                "payables" => [Payables],
                "inventory" => [Inventory],
                "assets" => [AssetCost, AccumulatedDepreciation],
                _ => []
            };
            foreach (var (account, value) in request.GeneralLedger ?? new Dictionary<string, string>())
            {
                if (!Controls.Contains(account))
                    throw new RegisterInputException("照合対象の統制勘定を確認してください。");
                GeneralLedger.Add(account, Parse(value, request.Scale, "総勘定元帳残高"));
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
            Events = request.Events.OrderBy(row => row.Date).ToArray();
            var seenTurnover = false;
            foreach (var row in Events)
            {
                if (row.Kind != "opening")
                    seenTurnover = true;
                else if (seenTurnover)
                    throw new RegisterInputException("期首残高の行は日付と入力順で通常取引より前に置いてください。", row.Id);
            }
        }

        public BigInteger Money(RegisterEvent row, string? value, string label, bool allowZero = false)
        {
            var amount = Parse(value, Request.Scale, label, row.Id);
            if (amount < (allowZero ? 0 : 1))
                throw new RegisterInputException($"{label}は{(allowZero ? "0以上" : "0より大きい値")}を入力してください。", row.Id);
            return amount;
        }

        public string Offset(RegisterEvent row, string fallback)
        {
            if (row.Offset is null)
                return fallback;
            Identifier(row.Offset, "相手勘定", row.Id);
            if (Controls.Contains(row.Offset) || row.Offset == OpeningOffset)
                throw new RegisterInputException("相手勘定には統制勘定や期首相手勘定と異なる勘定を使用してください。", row.Id);
            return row.Offset;
        }

        public void Open(string account, BigInteger amount)
        {
            opening[account] = opening.GetValueOrDefault(account) + amount;
            opening[OpeningOffset] = opening.GetValueOrDefault(OpeningOffset) - amount;
        }

        public void Post(RegisterEvent row, params (string Account, BigInteger Amount)[] entries)
        {
            var postings = entries.Where(entry => !entry.Amount.IsZero)
                .Select(entry => new Posting(entry.Account, Request.Unit, Canonical(entry.Amount))).ToArray();
            if (postings.Length > 0)
                Drafts.Add(new(row.Id, row.Date, postings));
        }

        public AccountingInput Input => new([new(Request.Unit, Request.Scale)],
            opening.Select(entry => new Posting(entry.Key, Request.Unit, Canonical(entry.Value))).ToArray(),
            Drafts.Select(draft => new JournalEntry(draft.Id, draft.Postings)).ToArray());
    }

    private sealed record DatedDraft(string Id, DateOnly Date, IReadOnlyList<Posting> Postings);
    private sealed record Control(string Account, BigInteger Balance);
    private sealed record RegisterDetails(object Balances, object Movements, IReadOnlyList<Control> Controls);
    private sealed class RegisterInputException(string message, string? eventId = null) : Exception(message)
    {
        public string? EventId { get; } = eventId;
    }
}
