import { byId, element, formatMinor, formatNumber } from "./dom.js";
import { t } from "./text.js";

const empty = "—";

export function displayReport(body, controlNames, kindNames) {
  const { register, unit, scale, asOf, method, balances, movements, opening, drafts, ledger, reconciliation } = body;
  const money = minor => minor === undefined ? empty : formatMinor(minor, scale);
  const refs = [t("表示単位 {0}", unit)];
  if (asOf) refs.push(t("基準日 {0}", asOf));
  if (method) refs.push(method === "fifo" ? t("先入先出法") : t("移動平均法"));
  byId("register-result-note").textContent = refs.join(" · ");

  const reconcile = reconciliation.map(row => [
    controlNames.get(row.account), money(row.detail), money(row.draftGl), money(row.draftDifference),
    row.draftMatches ? t("一致") : t("差額あり"),
    money(row.externalGl), money(row.externalDifference),
    row.externalMatches === undefined ? t("未入力") : row.externalMatches ? t("一致") : t("差額あり"),
  ]);
  const failed = reconciliation.map(row => !row.draftMatches || row.externalMatches === false);
  byId("register-reconciliation").replaceChildren(report(t("統制勘定の照合"),
    [t("統制勘定"), t("明細合計"), t("Coreの仕訳案残高"), t("仕訳案の差額"), t("仕訳案"), t("総勘定元帳"), t("元帳の差額"), t("元帳照合")],
    reconcile, [1, 2, 3, 5, 6], failed));

  const resultPanels = [];
  const detailPanels = [];
  const source = movement => [movement.id, movement.date, kindNames.get(movement.kind)];
  if (register === "receivables" || register === "payables") {
    resultPanels.push(report(t("取引先別残高"), [t("取引先ID"), t("未決済残高")],
      balances.map(row => [row.party, money(row.balance)]), [1]));
    resultPanels.push(report(t("請求別残高"), [t("取引先ID"), t("請求ID"), t("期日"), t("請求・繰越額"), t("未決済残高"), t("延滞日数")],
      balances.flatMap(({ party, documents }) => documents.map(row => [
        party, row.id, row.due ?? empty, money(row.original), money(row.balance), row.overdueDays ?? empty,
      ])), [3, 4, 5]));
    detailPanels.push(report(t("取引履歴"), [t("取引ID"), t("日付"), t("種類"), t("取引先ID"), t("請求ID"), t("金額"), t("請求残高")],
      movements.map(row => [...source(row), row.party, row.item, money(row.amount), money(row.balance)]), [5, 6]));
  } else if (register === "inventory") {
    resultPanels.push(report(t("品目別在庫残高"), [t("品目ID"), t("在庫数量"), t("在庫原価")],
      balances.map(row => [row.item, formatNumber(row.quantity), money(row.amount)]), [1, 2]));
    if (method === "fifo") {
      resultPanels.push(report(t("残存ロット"), [t("品目ID"), t("受入取引ID"), t("残存数量"), t("残存原価")],
        balances.flatMap(row => row.layers.map(lot => [row.item, lot.receiptId, formatNumber(lot.quantity), money(lot.amount)])),
        [2, 3]));
    }
    detailPanels.push(report(t("在庫受払履歴"), [t("取引ID"), t("日付"), t("種類"), t("品目ID"), t("数量"), t("原価"), t("在庫数量"), t("在庫原価")],
      movements.map(row => [...source(row), row.item, formatNumber(row.quantity), money(row.amount),
        formatNumber(row.balanceQuantity), money(row.balanceAmount)]),
      [4, 5, 6, 7]));
    if (method === "fifo") {
      detailPanels.push(report(t("払出原価のロット別内訳"), [t("払出取引ID"), t("品目ID"), t("受入取引ID"), t("払出数量"), t("払出原価")],
        movements.flatMap(row => (row.allocations ?? []).map(lot =>
          [row.id, row.item, lot.receiptId, formatNumber(lot.quantity), money(lot.amount)])), [3, 4]));
    }
  } else {
    resultPanels.push(report(t("資産別残高"),
      [t("資産ID"), t("取得・繰越日"), t("取得原価"), t("償却累計額"), t("帳簿価額"), t("残存価額"), t("償却済／耐用期間"), t("状態")],
      balances.map(row => [row.item, row.openedOn, money(row.gross), money(row.accumulated), money(row.bookValue),
        money(row.residual), `${row.elapsed} / ${row.life}`, row.disposed ? t("処分済") : t("保有中")]), [2, 3, 4, 5, 6]));
    detailPanels.push(report(t("資産の取引履歴"),
      [t("取引ID"), t("日付"), t("種類"), t("資産ID"), t("償却額"), t("除却原価"), t("除却累計額"), t("売却代金"), t("処分損益"), t("帳簿価額")],
      movements.map(row => [...source(row), row.item, money(row.depreciation), money(row.disposedCost),
        money(row.disposedAccumulated), money(row.proceeds), money(row.gainOrLoss), money(row.bookValue)]), [4, 5, 6, 7, 8, 9]));
  }
  byId("register-balances").replaceChildren(...resultPanels);
  byId("register-movements").replaceChildren(...detailPanels);
  byId("register-drafts").replaceChildren(
    report(t("期首残高"), [t("勘定ID"), t("残高（借方正・貸方負）")], opening.map(row => [row.account, money(row.amount)]), [1]),
    report(t("取引別の仕訳案"), [t("取引ID"), t("日付"), t("勘定ID"), t("金額（借方正・貸方負）")],
      drafts.flatMap(row => row.postings.map(posting => [row.id, row.date, posting.account, money(posting.amount)])), [3]),
    report(t("Coreの試算表"), [t("勘定ID"), t("期首残高"), t("借方"), t("貸方"), t("期末残高")],
      ledger.rows.map(row => [row.account, money(row.opening), money(row.debit), money(row.credit), money(row.closing)]),
      [1, 2, 3, 4]),
  );
}

function report(title, columns, rows, numeric, failed = []) {
  const section = element("section", undefined, "register-report");
  section.append(element("h3", title));
  if (rows.length === 0) {
    section.append(element("p", t("該当する明細はありません。"), "field-note"));
    return section;
  }
  const wrapper = element("div", undefined, "scroll-table");
  wrapper.tabIndex = 0;
  wrapper.setAttribute("role", "region");
  wrapper.setAttribute("aria-label", title);
  const table = element("table", undefined, "book-table");
  table.setAttribute("aria-label", title);
  const head = table.createTHead().insertRow();
  columns.forEach((column, index) => {
    const header = element("th", column, numeric.includes(index) ? "numeric" : undefined);
    header.scope = "col";
    head.append(header);
  });
  const body = table.createTBody();
  rows.forEach((row, index) => {
    const tr = body.insertRow();
    if (failed[index]) tr.dataset.mismatch = "true";
    row.forEach((value, column) => tr.append(element("td", value, numeric.includes(column) ? "numeric" : undefined)));
  });
  wrapper.append(table);
  section.append(wrapper);
  return section;
}
