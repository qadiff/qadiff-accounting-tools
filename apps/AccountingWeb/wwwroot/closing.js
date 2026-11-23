import { bookTable } from "./books.js";
import { byId, element } from "./dom.js";
import { openingTable } from "./statements.js";

function section(title, contents, testId) {
  const panel = element("section", undefined, "closing-details-section");
  const content = element("div", undefined, "scroll-table");
  if (testId) content.dataset.testid = testId;
  content.append(contents);
  panel.append(element("h3", title), content);
  return panel;
}

function renderClosing(record, names) {
  const { unadjusted, adjusted, closed, closingEntries, summaryAccount, nextOpening } = record.result;
  const label = account => account === summaryAccount ? "損益" : names.get(account) ?? account;
  const balances = ledger => new Map(ledger.rows.map(row => [row.account, row.closing]));
  const before = balances(unadjusted);
  const after = balances(adjusted);
  const rows = closed.rows.map(row => [label(row.account), before.get(row.account) ?? "0", after.get(row.account) ?? "0", row.closing]);
  const comparison = bookTable(["科目", "整理前の残高", "整理後の残高", "締切後の残高"], rows);

  const entries = closingEntries.map((entry, index) => {
    const rows = entry.postings.map(posting => {
      const amount = BigInt(posting.amount);
      return [label(posting.account), amount >= 0n ? amount : 0n, amount < 0n ? -amount : 0n];
    });
    const title = index === 0 ? "収益と費用を損益へ振替" : "純損益を純資産へ振替";
    return section(title, bookTable(["科目", "借方", "貸方"], rows), "closing-entry-" + index);
  });
  byId("closing-details").replaceChildren(
    section("決算整理と締切の比較 · 借方＋／貸方−", comparison, "closing-balances"),
    ...entries,
    section("翌期首の残高", openingTable(nextOpening, names), "next-opening"),
  );
}

export function createClosing(onClose, onNextPeriod) {
  const panel = byId("closing");
  const status = byId("closing-status");
  const start = byId("close-period");
  const next = byId("start-next-period");
  const account = byId("closing-account");
  const picker = byId("closed-period");
  let current;
  let names;

  start.addEventListener("click", () => onClose(account.value));
  next.addEventListener("click", onNextPeriod);
  account.addEventListener("change", () => { current.closingAccount = account.value; });
  const selectedRecord = () => current.history[Number(picker.value)];
  picker.addEventListener("change", () => renderClosing(selectedRecord(), names));
  byId("download-period").addEventListener("click", () => {
    const record = selectedRecord();
    const url = URL.createObjectURL(new Blob([JSON.stringify(record, null, 2) + "\n"], { type: "application/json" }));
    const link = element("a");
    link.href = url;
    link.download = "qadiff-period-" + record.period + ".json";
    link.click();
    setTimeout(() => URL.revokeObjectURL(url), 0);
  });

  function setBusy(busy) {
    start.disabled = busy;
    account.disabled = busy || Boolean(current?.closed);
  }

  function open(lesson, period, accountNames) {
    current = period;
    names = accountNames;
    panel.hidden = !lesson.closingAccount;
    byId("closing-nav").hidden = panel.hidden;
    if (panel.hidden) return;

    byId("period-label").textContent = "第" + period.number + "期" + (period.closed ? " · 締切済み" : " · 入力中");
    account.replaceChildren(...lesson.accounts.filter(item => item.kind === "equity")
      .map(item => new Option(item.name, item.id)));
    account.value = period.closingAccount;
    start.hidden = Boolean(period.closed);
    next.hidden = !period.closed;
    status.textContent = period.closed ? "締切仕訳と翌期首の残高を計算しました。" : "";
    setBusy(false);

    byId("closing-history").hidden = period.history.length === 0;
    picker.replaceChildren(...period.history.map((record, index) => new Option("第" + record.period + "期", String(index))));
    if (period.history.length) {
      picker.value = String(period.history.length - 1);
      renderClosing(selectedRecord(), names);
    }
  }

  return { open, setBusy, message(text) { status.textContent = text; } };
}
