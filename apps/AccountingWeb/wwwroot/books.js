import { byId, element, formatAmount } from "./dom.js";

function bookTable(headers, rows) {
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

const sides = amount => amount < 0n ? [0n, -amount] : [amount, 0n];

function showWorkpaper(rows, lesson, names, journal) {
  const paper = byId("workpaper");
  paper.hidden = !lesson.adjustmentEntryIds;
  byId("workpaper-link").hidden = paper.hidden;
  if (paper.hidden) return;
  const adjust = new Set(lesson.adjustmentEntryIds);
  const totals = new Map();
  for (const entry of journal) {
    if (!adjust.has(entry.id)) continue;
    for (const line of entry.lines) {
      const pair = totals.get(line.account) ?? [0n, 0n];
      pair[line.side === "debit" ? 0 : 1] += BigInt(line.amount);
      totals.set(line.account, pair);
    }
  }
  const income = new Set(lesson.accounts.filter(account =>
    account.kind === "revenue" || account.kind === "expense").map(account => account.id));
  let profit = 0n;
  const display = rows.map(row => {
    const [debit, credit] = totals.get(row.account) ?? [0n, 0n];
    const closing = BigInt(row.closing);
    const before = closing - debit + credit;
    const goesToIncome = income.has(row.account);
    if (goesToIncome) profit -= closing;
    return [
      names.get(row.account), ...sides(before), debit, credit,
      ...sides(goesToIncome ? closing : 0n), ...sides(goesToIncome ? 0n : closing),
    ];
  });
  display.push([profit < 0n ? "当期純損失" : "当期純利益", 0n, 0n, 0n, 0n, ...sides(profit), ...sides(-profit)]);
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
    const { ledger, journal } = current;
    const account = selector.value;
    const balance = ledger.rows.find(row => row.account === account);
    if (!balance) {
      accountLedger.replaceChildren();
      return;
    }

    let running = BigInt(balance.opening);
    const movements = [["期首", 0n, 0n, running]];
    for (const [index, entry] of journal.entries()) {
      let debit = 0n;
      let credit = 0n;
      for (const line of entry.lines) {
        if (line.account !== account) continue;
        if (line.side === "debit") debit += BigInt(line.amount);
        else credit += BigInt(line.amount);
      }
      if (debit === 0n && credit === 0n) continue;
      running += debit - credit;
      const label = "仕訳 " + (index + 1) + (entry.memo ? " " + entry.memo : "");
      movements.push([label, debit, credit, running]);
    }
    accountLedger.replaceChildren(bookTable(["摘要", "借方", "貸方", "残高"], movements));
  }

  function show(ledger, lesson, names, journal) {
    current = { ledger, journal };
    const trial = byId("trial-balance");
    const empty = ledger.rows.length === 0;
    const previous = selector.value;
    selector.replaceChildren(...ledger.rows.map(row => new Option(names.get(row.account), row.account)));
    if (ledger.rows.some(row => row.account === previous)) selector.value = previous;
    selector.hidden = empty;
    byId("books").querySelector(".ledger-picker").hidden = empty;
    if (empty) {
      trial.replaceChildren(element("p", "試算表に表示する残高・仕訳はありません。", "book-note"));
    } else {
      const rows = ledger.rows.map(row =>
        [names.get(row.account), row.opening, row.debit, row.credit, row.closing]);
      const totals = ["opening", "debit", "credit", "closing"].map(
        key => ledger.rows.reduce((sum, row) => sum + BigInt(row[key]), 0n));
      rows.push(["合計", ...totals]);
      trial.replaceChildren(bookTable(["勘定科目", "期首残高", "借方合計", "貸方合計", "期末残高"], rows));
    }
    showAccount();
    showWorkpaper(ledger.rows, lesson, names, journal);
    const carry = byId("carry-balances");
    carry.replaceChildren(ledger.carryForward.length
      ? bookTable(["勘定科目", "期末残高"], ledger.carryForward.map(row =>
        [names.get(row.account), row.amount]))
      : element("p", "残高は0円です。", "book-note"));
  }

  return {
    show,
    hideWorkpaper() {
      byId("workpaper").hidden = true;
      byId("workpaper-link").hidden = true;
    },
  };
}
