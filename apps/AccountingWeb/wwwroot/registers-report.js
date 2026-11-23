import { byId, element, formatAmount } from "./dom.js";

const empty = "—";

export function displayReport(body, controlNames, kindNames) {
  const { register, unit, scale, asOf, method, balances, movements, opening, drafts, ledger, reconciliation } = body;
  const money = minor => {
    if (minor === undefined) return empty;
    const negative = minor.startsWith("-");
    const digits = (negative ? minor.slice(1) : minor).padStart(scale + 1, "0");
    const whole = scale ? digits.slice(0, -scale) : digits;
    const fraction = scale ? `.${digits.slice(-scale)}` : "";
    return `${negative ? "−" : ""}${formatAmount(whole)}${fraction}`;
  };
  const refs = [`表示単位 ${unit}`];
  if (asOf) refs.push(`基準日 ${asOf}`);
  if (method) refs.push(method === "fifo" ? "先入先出法" : "移動平均法");
  byId("register-result-note").textContent = refs.join(" · ");

  const reconcile = reconciliation.map(row => [
    controlNames.get(row.account), money(row.detail), money(row.draftGl), money(row.draftDifference),
    row.draftMatches ? "一致" : "差額あり",
    money(row.externalGl), money(row.externalDifference),
    row.externalMatches === undefined ? "未入力" : row.externalMatches ? "一致" : "差額あり",
  ]);
  const failed = reconciliation.map(row => !row.draftMatches || row.externalMatches === false);
  byId("register-reconciliation").replaceChildren(report("統制勘定の照合",
    ["統制勘定", "明細合計", "Coreの仕訳案残高", "仕訳案の差額", "仕訳案", "総勘定元帳", "元帳の差額", "元帳照合"],
    reconcile, [1, 2, 3, 5, 6], failed));

  const resultPanels = [];
  const detailPanels = [];
  const source = movement => [movement.id, movement.date, kindNames.get(movement.kind)];
  if (register === "receivables" || register === "payables") {
    resultPanels.push(report("取引先別残高", ["取引先ID", "未決済残高"],
      balances.map(row => [row.party, money(row.balance)]), [1]));
    resultPanels.push(report("請求別残高", ["取引先ID", "請求ID", "期日", "請求・繰越額", "未決済残高", "延滞日数"],
      balances.flatMap(({ party, documents }) => documents.map(row => [
        party, row.id, row.due ?? empty, money(row.original), money(row.balance), row.overdueDays ?? empty,
      ])), [3, 4, 5]));
    detailPanels.push(report("取引履歴", ["取引ID", "日付", "種類", "取引先ID", "請求ID", "金額", "請求残高"],
      movements.map(row => [...source(row), row.party, row.item, money(row.amount), money(row.balance)]), [5, 6]));
  } else if (register === "inventory") {
    resultPanels.push(report("品目別在庫残高", ["品目ID", "在庫数量", "在庫原価"],
      balances.map(row => [row.item, row.quantity, money(row.amount)]), [1, 2]));
    if (method === "fifo") {
      resultPanels.push(report("残存ロット", ["品目ID", "受入取引ID", "残存数量", "残存原価"],
        balances.flatMap(row => row.layers.map(lot => [row.item, lot.receiptId, lot.quantity, money(lot.amount)])), [2, 3]));
    }
    detailPanels.push(report("在庫受払履歴", ["取引ID", "日付", "種類", "品目ID", "数量", "原価", "在庫数量", "在庫原価"],
      movements.map(row => [...source(row), row.item, row.quantity, money(row.amount), row.balanceQuantity, money(row.balanceAmount)]),
      [4, 5, 6, 7]));
    if (method === "fifo") {
      detailPanels.push(report("払出原価のロット別内訳", ["払出取引ID", "品目ID", "受入取引ID", "払出数量", "払出原価"],
        movements.flatMap(row => (row.allocations ?? []).map(lot => [row.id, row.item, lot.receiptId, lot.quantity, money(lot.amount)])), [3, 4]));
    }
  } else {
    resultPanels.push(report("資産別残高",
      ["資産ID", "取得・繰越日", "取得原価", "償却累計額", "帳簿価額", "残存価額", "償却済／耐用期間", "状態"],
      balances.map(row => [row.item, row.openedOn, money(row.gross), money(row.accumulated), money(row.bookValue),
        money(row.residual), `${row.elapsed} / ${row.life}`, row.disposed ? "処分済" : "保有中"]), [2, 3, 4, 5, 6]));
    detailPanels.push(report("資産の取引履歴",
      ["取引ID", "日付", "種類", "資産ID", "償却額", "除却原価", "除却累計額", "売却代金", "処分損益", "帳簿価額"],
      movements.map(row => [...source(row), row.item, money(row.depreciation), money(row.disposedCost),
        money(row.disposedAccumulated), money(row.proceeds), money(row.gainOrLoss), money(row.bookValue)]), [4, 5, 6, 7, 8, 9]));
  }
  byId("register-balances").replaceChildren(...resultPanels);
  byId("register-movements").replaceChildren(...detailPanels);
  byId("register-drafts").replaceChildren(
    report("期首残高", ["勘定ID", "残高（借方正・貸方負）"], opening.map(row => [row.account, money(row.amount)]), [1]),
    report("取引別の仕訳案", ["取引ID", "日付", "勘定ID", "金額（借方正・貸方負）"],
      drafts.flatMap(row => row.postings.map(posting => [row.id, row.date, posting.account, money(posting.amount)])), [3]),
    report("Coreの試算表", ["勘定ID", "期首残高", "借方", "貸方", "期末残高"],
      ledger.rows.map(row => [row.account, money(row.opening), money(row.debit), money(row.credit), money(row.closing)]),
      [1, 2, 3, 4]),
  );
}

function report(title, columns, rows, numeric, failed = []) {
  const section = element("section", undefined, "register-report");
  section.append(element("h3", title));
  if (rows.length === 0) {
    section.append(element("p", "該当する明細はありません。", "field-note"));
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
