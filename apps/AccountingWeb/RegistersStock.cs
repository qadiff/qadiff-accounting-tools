using System.Numerics;

internal static partial class Registers
{
    private static RegisterDetails BuildSubledger(DraftLedger ledger, bool receivable)
    {
        var control = receivable ? Receivables : Payables;
        var direction = receivable ? 1 : -1;
        var documents = new Dictionary<(string Party, string Id), Invoice>();
        var movements = new List<SubledgerMovement>();
        foreach (var row in ledger.Events)
        {
            switch (row.Kind)
            {
                case "opening":
                    Fields(row, "party", "amount", "due");
                    break;
                case "invoice":
                    Fields(row, "party", "amount", "due", "offset");
                    break;
                case "payment":
                case "credit":
                    Fields(row, "party", "amount", "offset");
                    break;
                default:
                    throw new RegisterInputException("補助元帳の取引の種類を確認してください。", row.Id);
            }

            Identifier(row.Party, "取引先ID", row.Id);
            var key = (row.Party!, row.Item);
            var amount = ledger.Money(row, row.Amount, "金額");
            var signed = direction * amount;
            switch (row.Kind)
            {
                case "opening":
                case "invoice":
                    if (!documents.TryAdd(key, new Invoice(amount, row.Due)))
                        throw new RegisterInputException("取引先ごとの請求IDを重複させないでください。", row.Id);
                    if (row.Kind == "opening")
                        ledger.Open(control, signed);
                    else
                        ledger.Post(row, (control, signed), (ledger.Offset(row, receivable ? "sales" : "purchases"), -signed));
                    break;
                case "payment":
                case "credit":
                    if (!documents.TryGetValue(key, out var invoice))
                        throw new RegisterInputException("同じ取引先の請求IDを指定してください。先に請求を入力します。", row.Id);
                    if (amount > invoice.Balance)
                        throw new RegisterInputException("決済または減額が請求残高を超えています。", row.Id);
                    invoice.Balance -= amount;
                    var counterpart = row.Kind == "payment" ? "cash" : receivable ? "sales-returns" : "purchase-returns";
                    ledger.Post(row, (control, -signed), (ledger.Offset(row, counterpart), signed));
                    break;
            }
            movements.Add(new(row.Id, row.Date, row.Kind, key.Item1, row.Item, Canonical(amount),
                Canonical(documents[key].Balance)));
        }

        var balances = documents.GroupBy(entry => entry.Key.Party, StringComparer.Ordinal)
            .Select(group => new
            {
                Party = group.Key,
                Balance = Canonical(group.Aggregate(BigInteger.Zero, (total, entry) => total + entry.Value.Balance)),
                Documents = group.Select(entry => new
                {
                    Id = entry.Key.Id, entry.Value.Due, Original = Canonical(entry.Value.Original),
                    Balance = Canonical(entry.Value.Balance),
                    OverdueDays = ledger.Request.AsOf is DateOnly cutoff && entry.Value.Due is DateOnly due &&
                        entry.Value.Balance > 0 ? Math.Max(0, cutoff.DayNumber - due.DayNumber) : (int?)null
                }).ToArray()
            }).ToArray();
        var total = documents.Values.Aggregate(BigInteger.Zero, (sum, invoice) => sum + invoice.Balance);
        return new(balances, movements, [new(control, direction * total)]);
    }

    private sealed class Invoice(BigInteger amount, DateOnly? due)
    {
        public BigInteger Original { get; } = amount;
        public DateOnly? Due { get; } = due;
        public BigInteger Balance { get; set; } = amount;
    }

    private sealed record SubledgerMovement(
        string Id, DateOnly Date, string Kind, string Party, string Item, string Amount, string Balance);

    private const int QuantityScale = 6;
    private static string Quantity(BigInteger amount)
    {
        var digits = Canonical(amount).PadLeft(QuantityScale + 1, '0');
        return (digits[..^QuantityScale] + "." + digits[^QuantityScale..]).TrimEnd('0').TrimEnd('.');
    }

    private static RegisterDetails BuildInventory(DraftLedger ledger)
    {
        var fifo = ledger.Request.Method == "fifo";
        var items = new Dictionary<string, Stock>(StringComparer.Ordinal);
        var movements = new List<StockMovement>();
        foreach (var row in ledger.Events)
        {
            if (row.Kind is not ("opening" or "receipt" or "issue"))
                throw new RegisterInputException("在庫台帳の取引の種類を確認してください。", row.Id);
            switch (row.Kind)
            {
                case "opening":
                    Fields(row, "quantity", "amount");
                    break;
                case "receipt":
                    Fields(row, "quantity", "amount", "offset");
                    break;
                case "issue":
                    Fields(row, "quantity", "offset");
                    break;
            }
            var quantity = Parse(row.Quantity, QuantityScale, "数量", row.Id);
            if (quantity < 1)
                throw new RegisterInputException("数量は0より大きい値を入力してください。", row.Id);

            if (!items.TryGetValue(row.Item, out var item))
            {
                item = new Stock(fifo);
                items.Add(row.Item, item);
            }
            BigInteger amount;
            LotAllocation[]? allocations = null;
            if (row.Kind == "issue")
            {
                var account = ledger.Offset(row, "cost-of-goods-sold");
                (amount, allocations) = item.Issue(quantity, row.Id);
                ledger.Post(row, (account, amount), (Inventory, -amount));
            }
            else
            {
                amount = ledger.Money(row, row.Amount, "受入原価", allowZero: true);
                item.Receive(row.Id, quantity, amount);
                if (row.Kind == "opening")
                    ledger.Open(Inventory, amount);
                else
                    ledger.Post(row, (Inventory, amount), (ledger.Offset(row, "cash"), -amount));
            }
            movements.Add(new(row.Id, row.Date, row.Kind, row.Item, Quantity(quantity), Canonical(amount),
                Quantity(item.BalanceQuantity), Canonical(item.BalanceAmount), allocations));
        }

        var balances = items.Select(entry => new
        {
            Item = entry.Key, Quantity = Quantity(entry.Value.BalanceQuantity), Amount = Canonical(entry.Value.BalanceAmount),
            Layers = entry.Value.Layers.Select(layer => new LotAllocation(layer.Id,
                Quantity(layer.RemainingQuantity), Canonical(layer.RemainingAmount))).ToArray()
        }).ToArray();
        return new(balances, movements,
            [new(Inventory, items.Values.Aggregate(BigInteger.Zero, (total, item) => total + item.BalanceAmount))]);
    }

    private sealed class Stock(bool fifo)
    {
        private readonly Queue<CostLayer> layers = new();
        public IEnumerable<CostLayer> Layers => layers;
        public BigInteger BalanceQuantity => layers.Aggregate(BigInteger.Zero, (total, layer) => total + layer.RemainingQuantity);
        public BigInteger BalanceAmount => layers.Aggregate(BigInteger.Zero, (total, layer) => total + layer.RemainingAmount);

        public void Receive(string id, BigInteger quantity, BigInteger amount)
        {
            if (!fifo && layers.TryDequeue(out var old))
            {
                quantity += old.RemainingQuantity;
                amount += old.RemainingAmount;
            }
            layers.Enqueue(new(fifo ? id : null, quantity, amount));
        }

        public (BigInteger Amount, LotAllocation[] Allocations) Issue(BigInteger quantity, string eventId)
        {
            if (quantity > BalanceQuantity)
                throw new RegisterInputException("払出数量が現在庫を超えています。", eventId);
            var amount = BigInteger.Zero;
            var allocations = new List<LotAllocation>();
            while (quantity > 0)
            {
                var layer = layers.Peek();
                var used = BigInteger.Min(quantity, layer.RemainingQuantity);
                var cost = layer.Issue(used);
                allocations.Add(new(layer.Id, Quantity(used), Canonical(cost)));
                amount += cost;
                quantity -= used;
                if (layer.RemainingQuantity.IsZero)
                    layers.Dequeue();
            }
            return (amount, allocations.ToArray());
        }
    }

    private sealed class CostLayer(string? id, BigInteger originalQuantity, BigInteger originalAmount)
    {
        private readonly BigInteger initialQuantity = originalQuantity;
        private readonly BigInteger initialAmount = originalAmount;
        public string? Id { get; } = id;
        public BigInteger RemainingQuantity { get; private set; } = originalQuantity;
        public BigInteger RemainingAmount { get; private set; } = originalAmount;

        public BigInteger Issue(BigInteger quantity)
        {
            RemainingQuantity -= quantity;
            // Round cumulative consumption from the lot or moving-average pool, then post only the increment.
            // Splitting consecutive issues cannot alter their combined cost and exhausting stock releases its full value.
            var amountAfterIssue = initialAmount - RoundRatio(initialAmount, initialQuantity - RemainingQuantity, initialQuantity);
            var issued = RemainingAmount - amountAfterIssue;
            RemainingAmount = amountAfterIssue;
            return issued;
        }
    }

    private sealed record LotAllocation(string? ReceiptId, string Quantity, string Amount);
    private sealed record StockMovement(string Id, DateOnly Date, string Kind, string Item,
        string Quantity, string Amount, string BalanceQuantity, string BalanceAmount, IReadOnlyList<LotAllocation>? Allocations);
}
