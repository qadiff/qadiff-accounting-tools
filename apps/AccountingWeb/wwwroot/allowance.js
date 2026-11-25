import { bookTable } from "./books.js";
import { byId, formatAmount, inputNumber, jsonHeaders } from "./dom.js";
import { showMessage, text } from "./messages.js";

export function createAllowance(draft, apply) {
  const panel = byId("allowance-adjustment");
  const fields = byId("allowance-fields");
  const form = byId("allowance-form");
  const rate = byId("allowance-rate");
  const button = byId("calculate-allowance");
  const output = byId("allowance-output");
  const add = byId("apply-allowance");
  const status = byId("allowance-status");
  let proposal;
  let pending;
  let names;

  function invalidate() {
    pending?.abort();
    pending = undefined;
    proposal = undefined;
    button.disabled = false;
    output.hidden = true;
    status.textContent = "";
  }

  form.addEventListener("input", invalidate);
  form.addEventListener("submit", async event => {
    event.preventDefault();
    invalidate();
    const request = new AbortController();
    pending = request;
    button.disabled = true;
    showMessage(status, text.allowanceCalculating);
    try {
      const response = await fetch("/api/adjust-allowance", {
        method: "POST",
        headers: jsonHeaders,
        body: JSON.stringify({ ...draft(), allowanceRate: rate.value }),
        signal: request.signal,
      });
      const result = await response.json();
      if (request.signal.aborted) return;
      if (!response.ok) {
        showMessage(status, result.message ?? text.allowanceFailed);
        return;
      }
      for (const key of ["receivables", "existing", "required", "increase", "reversal"]) {
        byId("allowance-" + key).textContent = formatAmount(result[key]);
      }
      proposal = result.entry;
      const lines = proposal?.lines.map(line => [names.get(line.account),
        line.side === "debit" ? line.amount : "0", line.side === "credit" ? line.amount : "0"]);
      byId("allowance-proposal").replaceChildren(...(lines ? [bookTable(["科目", "借方", "貸方"], lines)] : []));
      add.hidden = !proposal;
      output.hidden = false;
      showMessage(status, proposal ? text.allowanceProposed : text.allowanceUnchanged);
    } catch {
      if (!request.signal.aborted) showMessage(status, text.resultUnavailable);
    } finally {
      if (pending === request) {
        pending = undefined;
        button.disabled = false;
      }
    }
  });

  add.addEventListener("click", () => {
    if (!proposal || fields.disabled) return;
    apply(proposal);
    invalidate();
    showMessage(status, text.allowanceAdded);
  });

  function setLocked(locked) {
    fields.disabled = locked;
    if (locked) invalidate();
  }

  return {
    invalidate, setLocked,
    open(lesson, locked, accountNames) {
      invalidate();
      panel.hidden = !lesson.allowance;
      rate.value = lesson.allowance ? inputNumber(lesson.allowance.defaultRate) : "";
      names = accountNames;
      setLocked(locked);
    },
  };
}
