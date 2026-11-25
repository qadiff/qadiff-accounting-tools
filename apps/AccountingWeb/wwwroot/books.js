import { byId, element, formatAmount } from "./dom.js";
import { showMessage, text } from "./messages.js";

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
    worksheet.profit.startsWith("-") ? "当期純損失" : "当期純利益", "0", "0", "0", "0",
    profitLine.incomeDebit, profitLine.incomeCredit, profitLine.positionDebit, profitLine.positionCredit,
  ]);
  const headers = ["勘定科目", ...["試算表", "修正記入", "PL", "BS"].flatMap(section =>
    [section + " 借方", section + " 貸方"])];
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

    const movements = [["期首", "0", "0", book.opening]];
    for (const line of book.lines) {
      const index = journal.findIndex(entry => entry.id === line.entry);
      const label = "仕訳 " + (index + 1) + (journal[index].memo ? " " + journal[index].memo : "");
      movements.push([label, line.debit, line.credit, line.balance]);
    }
    accountLedger.replaceChildren(bookTable(["摘要", "借方", "貸方", "残高"], movements));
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
      trial.replaceChildren(showMessage(element("p", undefined, "book-note"), text.noTrialBalance));
    } else {
      const rows = ledger.rows.map(row =>
        [names.get(row.account), row.opening, row.debit, row.credit, row.closing]);
      const { opening, debit, credit, closing } = worksheet.trialBalance;
      rows.push(["合計", opening, debit, credit, closing]);
      trial.replaceChildren(bookTable(["勘定科目", "期首残高", "借方合計", "貸方合計", "期末残高"], rows));
    }
    showAccount();
    showWorkpaper(worksheet, names, journal);
    const carry = byId("carry-balances");
    carry.replaceChildren(ledger.carryForward.length
      ? bookTable(["勘定科目", "期末残高"], ledger.carryForward.map(row =>
        [names.get(row.account), row.amount]))
      : showMessage(element("p", undefined, "book-note"), text.zeroBalances));
  }

  return {
    show,
    hideWorkpaper() {
      byId("workpaper").hidden = true;
      byId("workpaper-link").hidden = true;
    },
  };
}
