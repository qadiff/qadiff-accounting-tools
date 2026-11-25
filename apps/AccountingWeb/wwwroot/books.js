import { byId, element, formatAmount } from "./dom.js";
import { t } from "./text.js";

export function bookTable(headers, rows) {
  const table = element("table", undefined, "book-table");
  const head = table.createTHead().insertRow();
  for (const label of headers) {
    const heading = element("th", label);
    heading.scope = "col";
    head.append(heading);
  }
  const body = table.createTBody();
  for (const [label, ...amounts] of rows) {
    const row = body.insertRow();
    const first = element("th", label);
    first.scope = "row";
    row.append(first);
    for (const amount of amounts) row.insertCell().textContent = formatAmount(amount);
  }
  return table;
}

// Every amount below comes from Core's worksheet response; this file only lays the values out.
function showWorkpaper(worksheet, names, journal) {
  const paper = byId("workpaper");
  paper.hidden = !journal.some(entry => entry.isAdjustment);
  byId("workpaper-link").hidden = paper.hidden;
  if (paper.hidden) return;
  const display = worksheet.rows.map(row => [
    names.get(row.account), row.trialDebit, row.trialCredit, row.adjustmentDebit, row.adjustmentCredit,
    row.incomeDebit, row.incomeCredit, row.positionDebit, row.positionCredit,
  ]);
  const { profitLine } = worksheet;
  display.push([
    worksheet.profit.startsWith("-") ? t("当期純損失") : t("当期純利益"), "0", "0", "0", "0",
    profitLine.incomeDebit, profitLine.incomeCredit, profitLine.positionDebit, profitLine.positionCredit,
  ]);
  const headers = [t("勘定科目"), ...[t("試算表"), t("修正記入"), "PL", "BS"].flatMap(section =>
    [t("{0} 借方", section), t("{0} 貸方", section)])];
  byId("workpaper-table").replaceChildren(bookTable(headers, display));
}

export function createBooks() {
  const selector = byId("ledger-account");
  const accountLedger = byId("account-ledger");
  let current;
  selector.addEventListener("change", showAccount);
  byId("workpaper-link").addEventListener("click", () => { byId("workpaper").open = true; });

  function showAccount() {
    const { ledger, journal, accountLedgers } = current;
    const account = selector.value;
    const balance = ledger.rows.find(row => row.account === account);
    const book = accountLedgers.find(item => item.account === account);
    if (!balance || !book) {
      accountLedger.replaceChildren();
      return;
    }

    const movements = [[t("期首"), "0", "0", book.opening]];
    for (const line of book.lines) {
      const index = journal.findIndex(entry => entry.id === line.entry);
      const label = journal[index].memo ? t("仕訳 {0} {1}", index + 1, journal[index].memo) : t("仕訳 {0}", index + 1);
      movements.push([label, line.debit, line.credit, line.balance]);
    }
    accountLedger.replaceChildren(bookTable([t("摘要"), t("借方"), t("貸方"), t("残高")], movements));
  }

  function show(ledger, names, journal, { worksheet, accountLedgers }) {
    current = { ledger, journal, accountLedgers };
    const trial = byId("trial-balance");
    const empty = ledger.rows.length === 0;
    const previous = selector.value;
    selector.replaceChildren(...ledger.rows.map(row => new Option(names.get(row.account), row.account)));
    if (ledger.rows.some(row => row.account === previous)) selector.value = previous;
    selector.hidden = empty;
    byId("books").querySelector(".ledger-picker").hidden = empty;
    if (empty) {
      trial.replaceChildren(element("p", t("試算表に表示する残高・仕訳はありません。"), "book-note"));
    } else {
      const rows = ledger.rows.map(row =>
        [names.get(row.account), row.opening, row.debit, row.credit, row.closing]);
      const { opening, debit, credit, closing } = worksheet.trialBalance;
      rows.push([t("合計"), opening, debit, credit, closing]);
      trial.replaceChildren(bookTable([t("勘定科目"), t("期首残高"), t("借方合計"), t("貸方合計"), t("期末残高")], rows));
    }
    showAccount();
    showWorkpaper(worksheet, names, journal);
    const carry = byId("carry-balances");
    carry.replaceChildren(ledger.carryForward.length
      ? bookTable([t("勘定科目"), t("期末残高")], ledger.carryForward.map(row =>
        [names.get(row.account), row.amount]))
      : element("p", t("残高は0円です。"), "book-note"));
  }

  return {
    show,
    hideWorkpaper() {
      byId("workpaper").hidden = true;
      byId("workpaper-link").hidden = true;
    },
  };
}
