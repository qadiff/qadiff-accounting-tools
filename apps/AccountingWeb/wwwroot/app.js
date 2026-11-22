import { byId, element } from "./dom.js";
import { createJournal } from "./journal.js";
import { createReports, openingTable } from "./statements.js";

const drafts = new Map();
const lessonList = byId("lesson-list");
const gradeButtons = [...document.querySelectorAll("[data-grade]")];
const calculation = byId("calculate");
const status = byId("calculation-status");
const error = byId("calculation-error");
const reports = createReports();
const journal = createJournal(() => {
  cancelCalculation();
  setError();
  status.textContent = "";
  reports.hide("仕訳を変更しました。財務3表を再計算してください。");
});
let lessons = [];
let selected;
let names;
let pending;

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
  status.textContent = "計算しています。";
  reports.hide("入力した仕訳から財務3表を計算しています。");
  try {
    const response = await fetch("/api/calculate", {
      method: "POST",
      headers: { "Content-Type": "application/json" },
      body: JSON.stringify({ lessonId: selected.id, entries: journal.payload() }),
      signal: request.signal,
    });
    const result = await response.json();
    if (request.signal.aborted) return;
    if (response.ok) {
      reports.show(result, names);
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
  byId("lesson-description").textContent = lesson.description;
  byId("opening-table").replaceChildren(openingTable(lesson.opening, names));
  byId("opening").open = false;
  byId("guide-pl").textContent = lesson.guide.profitAndLoss;
  byId("guide-bs").textContent = lesson.guide.balanceSheet;
  byId("guide-cs").textContent = lesson.guide.cashFlow;
  byId("guide-try").textContent = lesson.guide.tryIt;
  const source = byId("source-link");
  const external = element("span", " ↗");
  external.setAttribute("aria-hidden", "true");
  source.href = lesson.source.url;
  source.replaceChildren(lesson.source.label, external);
  for (const button of lessonList.children) {
    if (button.dataset.lesson === lesson.id) button.setAttribute("aria-current", "true");
    else button.removeAttribute("aria-current");
  }
  journal.open(lesson.accounts, drafts.get(lesson.id));
  reports.selectFirst();
  void calculate();
}

function makeTopic(lesson) {
  const button = element("button", undefined, "topic-button");
  button.type = "button";
  button.dataset.lesson = lesson.id;
  button.dataset.gradeLevel = lesson.grade;
  button.dataset.testid = "lesson-" + lesson.id;
  const arrow = element("span", "›", "topic-arrow");
  arrow.setAttribute("aria-hidden", "true");
  button.append(
    element("span", lesson.grade + "級  ·  " + lesson.category, "topic-meta"),
    element("span", lesson.title, "topic-name"),
    arrow,
  );
  button.addEventListener("click", () => {
    if (selected !== lesson) openLesson(lesson);
  });
  return button;
}

async function loadLessons() {
  const message = byId("workspace-loading");
  try {
    const response = await fetch("/api/lessons");
    if (!response.ok) throw new Error("Lesson request failed.");
    lessons = await response.json();
    lessonList.replaceChildren(...lessons.map(makeTopic));
    openLesson(lessons[0]);
    message.hidden = true;
    byId("workspace-main").hidden = false;
    gradeButtons.forEach(button => { button.disabled = false; });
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

for (const button of gradeButtons) {
  button.disabled = true;
  button.addEventListener("click", () => {
    const grade = button.dataset.grade;
    const matches = level => grade === "all" || grade === String(level);
    gradeButtons.forEach(item => item.setAttribute("aria-pressed", item === button));
    for (const topic of lessonList.children) topic.hidden = !matches(topic.dataset.gradeLevel);
    if (!matches(selected.grade)) openLesson(lessons.find(lesson => matches(lesson.grade)));
  });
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
