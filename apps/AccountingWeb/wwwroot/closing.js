import { bookTable } from "./books.js";
import { byId, element } from "./dom.js";
import { t } from "./text.js";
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
  const { unadjusted, adjusted, closed, closingColumns, summaryAccount, nextOpening } = record.result;
  const label = account => account === summaryAccount ? t("損益") : names.get(account) ?? account;
  const balances = ledger => new Map(ledger.rows.map(row => [row.account, row.closing]));
  const before = balances(unadjusted);
  const after = balances(adjusted);
  const rows = closed.rows.map(row => [label(row.account), before.get(row.account) ?? "0", after.get(row.account) ?? "0", row.closing]);
  const comparison = bookTable([t("勘定科目"), t("整理前の残高"), t("整理後の残高"), t("締切後の残高")], rows);

  const entries = closingColumns.map((columns, index) => {
    const rows = columns.map(column => [label(column.account), column.debit, column.credit]);
    const title = index === 0 ? t("収益と費用を損益へ振替") : t("純損益を純資産へ振替");
    return section(title, bookTable([t("勘定科目"), t("借方"), t("貸方")], rows), "closing-entry-" + index);
  });
  byId("closing-details").replaceChildren(
    section(t("決算整理と締切の比較 · 借方＋／貸方−"), comparison, "closing-balances"),
    ...entries,
    section(t("翌期首の残高"), openingTable(nextOpening, names), "next-opening"),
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
  const selectedRecord = () => current.history[picker.value];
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

    byId("period-label").textContent = period.closed ? t("第{0}期 · 締切済み", period.number) : t("第{0}期 · 入力中", period.number);
    account.replaceChildren(...lesson.accounts.filter(item => item.kind === "equity")
      .map(item => new Option(item.name, item.id)));
    account.value = period.closingAccount;
    start.hidden = Boolean(period.closed);
    next.hidden = !period.closed;
    status.textContent = period.closed ? t("締切仕訳と翌期首の残高を計算しました。") : "";
    setBusy(false);

    byId("closing-history").hidden = period.history.length === 0;
    picker.replaceChildren(...period.history.map((record, index) => new Option(t("第{0}期", record.period), String(index))));
    if (period.history.length) {
      picker.value = String(period.history.length - 1);
      renderClosing(selectedRecord(), names);
    }
  }

  return { open, setBusy, message(message) { status.textContent = message; } };
}
