using System.Numerics;

internal static partial class Registers
{
    private static RegisterDetails BuildAssets(DraftLedger ledger)
    {
        var assets = new Dictionary<string, Asset>(StringComparer.Ordinal);
        var movements = new List<AssetMovement>();
        foreach (var row in ledger.Events)
        {
            BigInteger? depreciation = null;
            BigInteger? disposedCost = null;
            BigInteger? disposedAccumulated = null;
            BigInteger? proceeds = null;
            BigInteger? gainOrLoss = null;
            Asset asset;
            switch (row.Kind)
            {
                case "opening":
                case "acquire":
                    asset = AddAsset(row, ledger);
                    if (!assets.TryAdd(row.Item, asset))
                        throw new RegisterInputException("同じ資産IDは一度だけ登録できます。", row.Id);
                    if (row.Kind == "opening")
                    {
                        ledger.Open(AssetCost, asset.Gross);
                        ledger.Open(AccumulatedDepreciation, -asset.Accumulated);
                    }
                    else
                        ledger.Post(row, (AssetCost, asset.Gross), (ledger.Offset(row, "cash"), -asset.Gross));
                    break;
                case "depreciate":
                    Fields(row, "periods", "offset");
                    asset = FindActive(assets, row);
                    var periods = Periods(row.Periods, "今回の償却期間数", row);
                    depreciation = asset.Depreciate(periods, row.Id);
                    ledger.Post(row, (ledger.Offset(row, "depreciation-expense"), depreciation.Value),
                        (AccumulatedDepreciation, -depreciation.Value));
                    break;
                case "dispose":
                    Fields(row, "amount", "proceeds", "offset");
                    asset = FindActive(assets, row);
                    disposedCost = row.Amount is null ? asset.Gross : ledger.Money(row, row.Amount, "除却する取得原価");
                    proceeds = ledger.Money(row, row.Proceeds, "売却代金", allowZero: true);
                    disposedAccumulated = asset.Dispose(disposedCost.Value, row.Id);
                    gainOrLoss = proceeds - (disposedCost - disposedAccumulated);
                    ledger.Post(row, (ledger.Offset(row, "cash"), proceeds.Value),
                        (AccumulatedDepreciation, disposedAccumulated.Value), (AssetCost, -disposedCost.Value),
                        (gainOrLoss > 0 ? "asset-disposal-gain" : "asset-disposal-loss", -gainOrLoss.Value));
                    break;
                default:
                    throw new RegisterInputException("固定資産台帳の取引の種類を確認してください。", row.Id);
            }

            movements.Add(new(row.Id, row.Date, row.Kind, row.Item, Canonical(asset.Gross),
                Canonical(asset.Accumulated), Canonical(asset.BookValue), asset.Elapsed,
                Display(depreciation), Display(disposedCost), Display(disposedAccumulated),
                Display(proceeds), Display(gainOrLoss)));
        }

        var balances = assets.Select(entry => new
        {
            Item = entry.Key, OpenedOn = entry.Value.OpenedOn, Gross = Canonical(entry.Value.Gross),
            Accumulated = Canonical(entry.Value.Accumulated), BookValue = Canonical(entry.Value.BookValue),
            Residual = Canonical(entry.Value.Residual), entry.Value.Life, entry.Value.Elapsed,
            Disposed = entry.Value.Gross.IsZero
        }).ToArray();
        return new(balances, movements, [
            new(AssetCost, assets.Values.Aggregate(BigInteger.Zero, (total, asset) => total + asset.Gross)),
            new(AccumulatedDepreciation, -assets.Values.Aggregate(BigInteger.Zero, (total, asset) => total + asset.Accumulated))
        ]);
    }

    private static Asset AddAsset(RegisterEvent row, DraftLedger ledger)
    {
        var opening = row.Kind == "opening";
        if (opening)
            Fields(row, "amount", "residual", "life", "accumulated", "periods");
        else
            Fields(row, "amount", "residual", "life", "offset");
        var gross = ledger.Money(row, row.Amount, "取得原価");
        var residual = ledger.Money(row, row.Residual, "残存価額", allowZero: true);
        var life = Periods(row.Life, "耐用期間数", row);
        if (residual > gross)
            throw new RegisterInputException("残存価額は取得原価以下にしてください。", row.Id);
        var accumulated = opening ? ledger.Money(row, row.Accumulated, "期首の償却累計額", allowZero: true) : 0;
        var elapsed = opening ? Periods(row.Periods, "期首までに償却した期間数", row, allowZero: true) : 0;
        if (elapsed > life || accumulated > gross - residual ||
            (elapsed == life && accumulated != gross - residual) || (elapsed == 0 && accumulated > 0))
            throw new RegisterInputException("期首の残存価額、償却累計額、償却済期間と耐用期間を確認してください。", row.Id);
        return new(row.Date, gross, residual, accumulated, life, elapsed);
    }

    private static Asset FindActive(Dictionary<string, Asset> assets, RegisterEvent row)
    {
        if (!assets.TryGetValue(row.Item, out var asset) || asset.Gross.IsZero)
            throw new RegisterInputException("未処分の資産IDを指定してください。先に取得または期首残高を入力します。", row.Id);
        return asset;
    }

    private static string? Display(BigInteger? amount) => amount is BigInteger value ? Canonical(value) : null;

    private sealed class Asset(DateOnly openedOn, BigInteger gross, BigInteger residual, BigInteger accumulated,
        int life, int elapsed)
    {
        private BigInteger depreciationBasis = gross - residual - accumulated;
        private int basisElapsed = elapsed;

        public DateOnly OpenedOn { get; } = openedOn;
        public BigInteger Gross { get; private set; } = gross;
        public BigInteger Residual { get; private set; } = residual;
        public BigInteger Accumulated { get; private set; } = accumulated;
        public BigInteger BookValue => Gross - Accumulated;
        public int Life { get; } = life;
        public int Elapsed { get; private set; } = elapsed;

        public BigInteger Depreciate(int periods, string eventId)
        {
            if (periods > Life - Elapsed)
                throw new RegisterInputException("償却期間数が残存する耐用期間を超えています。", eventId);
            var prior = RoundRatio(depreciationBasis, Elapsed - basisElapsed, Life - basisElapsed);
            Elapsed += periods;
            var updated = RoundRatio(depreciationBasis, Elapsed - basisElapsed, Life - basisElapsed);
            var depreciation = updated - prior;
            Accumulated += depreciation;
            return depreciation;
        }

        public BigInteger Dispose(BigInteger cost, string eventId)
        {
            if (cost > Gross)
                throw new RegisterInputException("除却する取得原価は未処分の取得原価以下にしてください。", eventId);
            var remainingCost = Gross - cost;
            var remainingResidual = RoundRatio(Residual, remainingCost, Gross);
            var removedResidual = Residual - remainingResidual;
            // Preserve both residual floors when proportional rounding assigns the last minor unit.
            var minimum = BigInteger.Max(0, Accumulated - (remainingCost - remainingResidual));
            var maximum = BigInteger.Min(Accumulated, cost - removedResidual);
            var removedAccumulated = BigInteger.Clamp(RoundRatio(Accumulated, cost, Gross), minimum, maximum);

            Gross = remainingCost;
            Residual = remainingResidual;
            Accumulated -= removedAccumulated;
            depreciationBasis = BookValue - Residual;
            basisElapsed = Elapsed;
            return removedAccumulated;
        }
    }

    private sealed record AssetMovement(string Id, DateOnly Date, string Kind, string Item, string Gross,
        string Accumulated, string BookValue, int Elapsed, string? Depreciation, string? DisposedCost,
        string? DisposedAccumulated, string? Proceeds, string? GainOrLoss);
}
