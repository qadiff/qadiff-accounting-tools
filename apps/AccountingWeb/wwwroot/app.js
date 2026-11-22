import { byId, element } from "./dom.js";
import { createBooks } from "./books.js";
import { createCatalog } from "./catalog.js";
import { createJournal } from "./journal.js";
import { createReports, openingTable } from "./statements.js";
import { createWorksheet } from "./worksheet.js";

const drafts = new Map();
const calculation = byId("calculate");
const status = byId("calculation-status");
const error = byId("calculation-error");
const reports = createReports();
const books = createBooks();
const worksheet = createWorksheet();
const catalog = createCatalog(openLesson);
const journal = createJournal(() => {
  cancelCalculation();
  setError();
  setExampleMatch(null);
  status.textContent = "";
  books.hideWorkpaper();
  reports.hide("仕訳を変更しました。財務3表を再計算してください。");
});
let selected;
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
  result.textContent = exampleMatches
    ? "例題の仕訳と一致しました。"
    : "例題の仕訳と異なります。勘定科目・貸借・金額・CS区分を見比べてください。";
});

function setError(message, entryId) {
  error.textContent = message ?? "";
  error.hidden = !message;
  journal.markError(entryId);
}

function cancelCalculation() {
  pending?.abort();
  pending = undefined;
  calculation.disabled = false;
}

async function calculate() {
  cancelCalculation();
  const request = new AbortController();
  pending = request;
  calculation.disabled = true;
  setError();
  setExampleMatch(null);
  status.textContent = "計算しています。";
  books.hideWorkpaper();
  reports.hide("入力した仕訳から財務3表を計算しています。");
  try {
    const entries = journal.payload();
    const response = await fetch("/api/calculate", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ lessonId: selected.id, entries }),
      signal: request.signal,
    });
    const result = await response.json();
    if (request.signal.aborted) return;
    if (response.ok) {
      reports.show(result, names);
      books.show(result.ledger, selected, names, entries);
      setExampleMatch(result.matchesExample);
      status.textContent = "3表を更新しました。";
    } else {
      status.textContent = "";
      reports.hide("仕訳を見直してから、もう一度計算してください。");
      setError(result.message ?? "財務3表を計算できませんでした。", result.entryId);
    }
  } catch {
    if (request.signal.aborted) return;
    status.textContent = "";
    reports.hide("財務3表を表示できませんでした。");
    setError("計算結果を取得できませんでした。もう一度お試しください。");
  } finally {
    if (pending === request) {
      pending = undefined;
      calculation.disabled = false;
    }
  }
}

function openLesson(lesson) {
  selected = lesson;
  names = new Map(lesson.accounts.map(account => [account.id, account.name]));
  if (!drafts.has(lesson.id)) drafts.set(lesson.id, structuredClone(lesson.entries));
  byId("lesson-level").textContent = lesson.grade + "級  ·  " + lesson.category;
  byId("lesson-title").textContent = lesson.title;
  byId("lesson-title").dataset.lessonId = lesson.id;
  byId("lesson-description").textContent = lesson.description;
  byId("opening-table").replaceChildren(openingTable(lesson.opening, names));
  byId("opening").open = false;
  byId("books").open = false;
  byId("workpaper").open = false;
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
  worksheet.open(lesson);
  journal.open(lesson.accounts, drafts.get(lesson.id));
  reports.selectFirst();
  void calculate();
}

async function loadLessons() {
  const message = byId("workspace-loading");
  try {
    const responses = await Promise.all([fetch("/api/lessons"), fetch("/api/coverage")]);
    if (responses.some(response => !response.ok)) throw new Error("Lesson request failed.");
    catalog.open(...await Promise.all(responses.map(response => response.json())));
    message.hidden = true;
    byId("workspace-main").hidden = false;
  } catch {
    const retry = element("button", "読み込み直す", "secondary-button");
    retry.type = "button";
    retry.addEventListener("click", () => {
      message.textContent = "練習テーマを読み込んでいます。";
      void loadLessons();
    });
    message.replaceChildren("練習テーマを読み込めませんでした。", retry);
  }
}

byId("journal-form").addEventListener("submit", event => {
  event.preventDefault();
  void calculate();
});
byId("reset").addEventListener("click", () => {
  drafts.set(selected.id, structuredClone(selected.entries));
  journal.open(selected.accounts, drafts.get(selected.id));
  void calculate();
});

void loadLessons();
