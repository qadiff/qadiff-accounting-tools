import { byId, element, jsonHeaders, languageHeaders } from "./dom.js";
import { showMessage, text } from "./messages.js";
import { culture } from "./number-culture.js";
import { createAllowance } from "./allowance.js";
import { createBooks } from "./books.js";
import { createCatalog } from "./catalog.js";
import { createClosing } from "./closing.js";
import { createJournal } from "./journal.js";
import { showSourceTables } from "./source-tables.js";
import { createReports, openingTable } from "./statements.js";
import { createWorksheet } from "./worksheet.js";

const periods = new Map();
const calculation = byId("calculate");
const journalFields = byId("journal-fields");
const status = byId("calculation-status");
const error = byId("calculation-error");
const reports = createReports();
const books = createBooks();
const worksheet = createWorksheet();
const closing = createClosing(account => calculate(account), startNextPeriod);
const allowance = createAllowance(draftRequest, entry => {
  period.entries.push(entry);
  journal.open(selected.accounts, period.entries);
  void calculate();
});
const catalog = createCatalog(openLesson);
const journal = createJournal(() => {
  cancelCalculation();
  allowance.invalidate();
  setError();
  setExampleMatch(null);
  status.textContent = "";
  books.hideWorkpaper();
  reports.hide(text.journalChanged);
}, () => selected.id);
let selected;
let period;
let names;
let pending;
let exampleMatches = null;

function setExampleMatch(matches) {
  exampleMatches = matches;
  byId("example-check").hidden = matches === null;
  byId("example-result").textContent = "";
}

byId("check-example").addEventListener("click", () => {
  const result = byId("example-result");
  result.dataset.match = String(exampleMatches);
  showMessage(result, exampleMatches ? text.matchesExample : text.differsFromExample);
});

function setError(message, entryId) {
  showMessage(error, message ?? "");
  error.hidden = !message;
  journal.markError(entryId);
}

function cancelCalculation() {
  pending?.abort();
  pending = undefined;
  calculation.disabled = false;
  closing.setBusy(false);
}

function showReports(statement, ledger, entries, book) {
  reports.show(statement, book.worksheet, names);
  books.show(ledger, names, entries, book);
  showMessage(status, text.statementsUpdated);
}

function draftRequest() {
  return { lessonId: selected.id, entries: journal.payload(), opening: period.opening };
}

async function calculate(closingAccount) {
  if (period.closed) return;
  cancelCalculation();
  const request = new AbortController();
  const close = closingAccount !== undefined;
  pending = request;
  calculation.disabled = true;
  if (close) {
    journalFields.disabled = true;
    allowance.setLocked(true);
    closing.setBusy(true);
    closing.message(text.closingCalculating);
  }
  setError();
  setExampleMatch(null);
  showMessage(status, text.calculating);
  books.hideWorkpaper();
  reports.hide(text.statementsCalculating);
  try {
    const payload = { ...draftRequest(), closingAccount };
    const { entries } = payload;
    const response = await fetch(close ? "/api/close-period" : "/api/calculate", {
      method: "POST",
      headers: jsonHeaders,
      body: JSON.stringify(payload),
      signal: request.signal,
    });
    const result = await response.json();
    if (request.signal.aborted) return;
    if (response.ok) {
      if (close) {
        // The journal amounts are kept as typed, so the record names the culture they were read in.
        period.closed = {
          period: period.number, numberCulture: culture.name,
          input: { ...payload, opening: period.opening ?? selected.opening }, result,
        };
        period.history.push(period.closed);
        closing.open(selected, period, names);
        showReports(result.statements, result.adjusted, entries, result);
      } else {
        showReports(result, result.ledger, entries, result);
        if (period.opening === null) setExampleMatch(result.matchesExample);
      }
    } else {
      status.textContent = "";
      reports.hide(text.reviewEntries);
      setError(result.message ?? text.statementsFailed, result.entryId);
      if (close) closing.message(result.message ?? text.closingFailed);
    }
  } catch {
    if (request.signal.aborted) return;
    status.textContent = "";
    reports.hide(text.statementsUnavailable);
    setError(text.resultUnavailable);
    if (close) closing.message(text.closingUnavailable);
  } finally {
    if (pending === request) {
      pending = undefined;
      calculation.disabled = false;
      journalFields.disabled = Boolean(period.closed);
      allowance.setLocked(Boolean(period.closed));
      closing.setBusy(false);
    }
  }
}

function showPeriod() {
  const opening = period.opening ?? selected.opening;
  byId("opening-table").replaceChildren(openingTable(opening, names));
  byId("opening").open = period.opening !== null;
  byId("books").open = false;
  byId("workpaper").open = false;
  byId("start-from-blank").hidden = period.opening !== null || selected.entries.length === 0;
  byId("reset").textContent = period.opening === null ? "例題に戻す" : "当期の仕訳を消去";
  journalFields.disabled = Boolean(period.closed);
  journal.open(selected.accounts, period.entries);
  closing.open(selected, period, names);
  allowance.open(selected, Boolean(period.closed), names);
  worksheet.open(period.opening === null ? selected : { id: selected.id });
  showSourceTables(period.opening === null ? selected : {});
  reports.selectFirst();

  if (period.closed) {
    const { input, result } = period.closed;
    showReports(result.statements, result.adjusted, input.entries, result);
    setExampleMatch(null);
    setError();
  } else {
    void calculate();
  }
}

function startNextPeriod() {
  if (!period.closed) return;
  period.number++;
  period.opening = period.closed.result.nextOpening;
  period.entries = [];
  period.closed = null;
  showPeriod();
  byId("opening").scrollIntoView({ block: "nearest" });
}

function openLesson(lesson) {
  cancelCalculation();
  selected = lesson;
  names = new Map(lesson.accounts.map(account => [account.id, account.name]));
  if (!periods.has(lesson.id)) periods.set(lesson.id, {
    number: 1, opening: null, entries: structuredClone(lesson.entries), closed: null, history: [],
    closingAccount: lesson.closingAccount,
  });
  period = periods.get(lesson.id);
  byId("lesson-level").textContent = lesson.grade + "級  ·  " + lesson.category;
  byId("lesson-title").textContent = lesson.title;
  byId("lesson-title").dataset.lessonId = lesson.id;
  byId("lesson-description").textContent = lesson.description;
  byId("guide-pl").textContent = lesson.guide.profitAndLoss;
  byId("guide-bs").textContent = lesson.guide.balanceSheet;
  byId("guide-cs").textContent = lesson.guide.cashFlow;
  byId("guide-try").textContent = lesson.guide.tryIt;
  byId("guide-try-title").textContent = lesson.entries.length ? "仕訳を変えてみる" : "考え方を確かめる";
  const source = byId("source-link");
  const external = element("span", " ↗");
  external.setAttribute("aria-hidden", "true");
  source.href = lesson.source.url;
  source.replaceChildren(lesson.source.label, external);
  byId("source-label").textContent = lesson.topicIds ? "出題範囲" : "参考問題";
  catalog.showLessonTopics(lesson);
  showPeriod();
}

async function loadLessons() {
  const message = byId("workspace-loading");
  showMessage(message, text.loadingTopics);
  try {
    const responses = await Promise.all(["/api/lessons", "/api/coverage"].map(url => fetch(url, { headers: languageHeaders })));
    if (responses.some(response => !response.ok)) throw new Error("Lesson request failed.");
    catalog.open(...await Promise.all(responses.map(response => response.json())));
    message.hidden = true;
    byId("workspace-main").hidden = false;
  } catch {
    const retry = element("button", "読み込み直す", "secondary-button");
    retry.type = "button";
    retry.addEventListener("click", () => void loadLessons());
    // The message is marked with its language; the retry button is one of the page's Japanese labels.
    message.replaceChildren(showMessage(element("span"), text.topicsUnavailable), retry);
  }
}

byId("journal-form").addEventListener("submit", event => {
  event.preventDefault();
  void calculate();
});
byId("reset").addEventListener("click", () => {
  allowance.invalidate();
  period.entries = period.opening === null ? structuredClone(selected.entries) : [];
  journal.open(selected.accounts, period.entries);
  void calculate();
});
byId("start-from-blank").addEventListener("click", () => {
  allowance.invalidate();
  period.entries = [];
  journal.open(selected.accounts, period.entries);
  void calculate();
  byId("add-entry").focus();
});

void loadLessons();
