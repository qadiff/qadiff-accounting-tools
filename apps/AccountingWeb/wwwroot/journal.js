import { byId, element, formatAmount, jsonHeaders } from "./dom.js";
import { showMessage, text } from "./messages.js";

const maxEntries = 100;
const maxLines = 20;

// An entry's debit and credit totals come from Core (/api/journal/totals). Amounts are sent as typed: the host reads
// them in the learner's number culture and lists the entries it cannot total as incomplete.
const totalsDelay = 250;

function isComplete(lines) {
  return lines.every(line => line.account && line.amount.trim());
}

// One debounced request per journal: Core returns the totals of every complete entry at once, so
// opening a lesson with many entries costs one Core call instead of one per entry.
function createTotals(lessonId) {
  const indicators = new Map();
  let timer;
  let request;

  function show(node, message, state = "") {
    showMessage(node, message);
    node.dataset.state = state;
  }

  async function fetchTotals(current, pending) {
    try {
      const response = await fetch("/api/journal/totals", {
        method: "POST",
        headers: jsonHeaders,
        body: JSON.stringify({
          lessonId: lessonId(),
          entries: pending.map(entry => ({
            id: entry.id, memo: "",
            lines: entry.lines.map(line => ({ account: line.account, side: line.side, amount: line.amount })),
          })),
        }),
        signal: current.signal,
      });
      const result = await response.json();
      if (request !== current) return;
      if (!response.ok) throw new Error("No totals");
      const totals = new Map(result.totals.map(total => [total.entry, total]));
      const incomplete = new Set(result.incomplete);
      for (const entry of pending) {
        const total = totals.get(entry.id);
        if (incomplete.has(entry.id)) show(indicators.get(entry), text.checkAccountsAndAmounts, "incomplete");
        else show(indicators.get(entry), total ? text.totals(formatAmount(total.debit), formatAmount(total.credit))
          : text.totalsFailed, total ? (total.balanced ? "balanced" : "mismatch") : "");
      }
    } catch {
      if (request !== current) return;
      for (const entry of pending) show(indicators.get(entry), text.totalsFailed);
    }
  }

  function schedule() {
    clearTimeout(timer);
    request?.abort();
    request = undefined;
    const pending = [];
    for (const [entry, node] of indicators) {
      if (isComplete(entry.lines)) {
        // A shown result (or the calculating text) stays until the new response replaces it, so the line does
        // not flicker on every edit. An entry that was incomplete, failed or is new has no result to keep.
        const result = node.dataset.state === "balanced" || node.dataset.state === "mismatch";
        if (!result && node.textContent !== text.totalsCalculating) show(node, text.totalsCalculating);
        pending.push(entry);
      } else {
        show(node, text.checkAccountsAndAmounts, "incomplete");
      }
    }
    if (pending.length === 0) return;
    const current = new AbortController();
    request = current;
    timer = setTimeout(() => void fetchTotals(current, pending), totalsDelay);
  }

  return {
    track(entry, node) {
      indicators.set(entry, node);
      return schedule;
    },
    reset() {
      clearTimeout(timer);
      request?.abort();
      request = undefined;
      indicators.clear();
    },
  };
}

export function createJournal(onEdit, lessonId) {
  const totals = createTotals(lessonId);
  const container = byId("entries");
  const addEntry = byId("add-entry");
  const entryTemplate = byId("entry-template");
  const lineTemplate = byId("line-template");
  let entries = [];
  let accounts = [];
  let nextId = 0;

  function makeLine(line, index, entry, refreshLines, updateBalance) {
    const row = lineTemplate.content.firstElementChild.cloneNode(true);
    const side = row.querySelector(".side");
    const account = row.querySelector(".account");
    const amount = row.querySelector(".amount");
    const activity = row.querySelector(".activity");
    const remove = row.querySelector(".remove-line");
    const fields = [
      [side, "side", "借方・貸方"], [account, "account", "勘定科目"],
      [amount, "amount", "金額"], [activity, "activity", "CS区分"],
    ];
    for (const [control, key, label] of fields) {
      control.dataset.testid = key + "-" + index;
      control.setAttribute("aria-label", label + " " + (index + 1));
    }
    const placeholder = new Option("科目を選択", "");
    account.append(placeholder, ...accounts.map(item => new Option(item.name, item.id)));
    side.value = line.side;
    account.value = line.account;
    amount.value = line.amount;
    activity.value = line.activity ?? "";

    function updateActivity() {
      activity.disabled = !accounts.some(item => item.id === line.account && item.kind === "cash");
      activity.options[0].textContent = activity.disabled ? "—" : "選択";
      if (activity.disabled) {
        line.activity = null;
        activity.value = "";
      }
    }
    updateActivity();
    for (const [control, key] of fields) {
      control.addEventListener(key === "amount" ? "input" : "change", () => {
        line[key] = control.value;
        if (key === "account") updateActivity();
        updateBalance();
        onEdit();
      });
    }

    remove.disabled = entry.lines.length === 1;
    remove.dataset.testid = "remove-line-" + index;
    remove.setAttribute("aria-label", "明細" + (index + 1) + "を削除");
    remove.addEventListener("click", () => {
      entry.lines.splice(index, 1);
      refreshLines(index < entry.lines.length ? index : entry.lines.length - 1);
      onEdit();
    });
    return row;
  }

  function makeEntry(entry, index) {
    const card = entryTemplate.content.firstElementChild.cloneNode(true);
    const number = "仕訳 " + (index + 1);
    card.dataset.testid = "entry-" + index;
    card.dataset.entryId = entry.id;
    card.setAttribute("aria-label", number);
    card.querySelector(".entry-number").textContent = number;
    const memo = card.querySelector(".entry-memo");
    memo.value = entry.memo;
    memo.setAttribute("aria-label", number + "の摘要");
    memo.addEventListener("input", () => {
      entry.memo = memo.value;
      onEdit();
    });
    const adjustment = card.querySelector(".is-adjustment");
    adjustment.checked = Boolean(entry.isAdjustment);
    adjustment.addEventListener("change", () => {
      entry.isAdjustment = adjustment.checked;
      onEdit();
    });

    const remove = card.querySelector(".remove-entry");
    remove.dataset.testid = "remove-entry";
    remove.setAttribute("aria-label", number + "を削除");
    remove.addEventListener("click", () => {
      entries.splice(index, 1);
      render();
      const nextCard = container.children[index < entries.length ? index : entries.length - 1];
      (nextCard?.querySelector(".entry-memo") ?? addEntry).focus();
      onEdit();
    });

    const lines = card.querySelector(".posting-lines");
    const balance = card.querySelector(".entry-balance");
    const addLine = card.querySelector(".add-line");
    const updateBalance = totals.track(entry, balance);
    function refreshLines(focusIndex) {
      lines.replaceChildren(...entry.lines.map((line, lineIndex) =>
        makeLine(line, lineIndex, entry, refreshLines, updateBalance)));
      addLine.disabled = entry.lines.length >= maxLines;
      updateBalance();
      if (focusIndex !== undefined) lines.children[focusIndex].querySelector(".account").focus();
    }
    addLine.addEventListener("click", () => {
      entry.lines.push({ account: "", side: "credit", amount: "" });
      refreshLines(entry.lines.length - 1);
      onEdit();
    });
    refreshLines();
    return card;
  }

  function render() {
    totals.reset();
    container.replaceChildren(...entries.map(makeEntry));
    if (entries.length === 0) {
      const description = accounts.length ? text.noEntriesUseOpening : text.calculatedByQuestions;
      container.append(showMessage(element("p", undefined, "calculation-status"), description));
    }
    addEntry.hidden = accounts.length === 0;
    addEntry.disabled = entries.length >= maxEntries;
  }

  addEntry.addEventListener("click", () => {
    let id;
    do { id = "manual-" + (++nextId); } while (entries.some(entry => entry.id === id));
    const entry = {
      id, memo: "", lines: [
        { account: "", side: "debit", amount: "" },
        { account: "", side: "credit", amount: "" },
      ],
    };
    entries.push(entry);
    render();
    container.lastElementChild.querySelector(".entry-memo").focus();
    onEdit();
  });

  function markError(entryId) {
    for (const row of container.querySelectorAll(".entry")) {
      if (row.dataset.entryId === entryId) {
        row.setAttribute("aria-invalid", "true");
        row.setAttribute("aria-describedby", "calculation-error");
        continue;
      }
      row.removeAttribute("aria-invalid");
      row.removeAttribute("aria-describedby");
    }
  }

  return {
    open(lessonAccounts, draftEntries) {
      accounts = lessonAccounts;
      entries = draftEntries;
      render();
    },
    payload() {
      return entries.map(entry => ({
        ...entry,
        lines: entry.lines.map(line => ({
          ...line, activity: line.activity || null,
        })),
      }));
    },
    markError,
  };
}
