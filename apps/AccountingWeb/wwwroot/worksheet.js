import { byId, element, formatAmount, jsonHeaders } from "./dom.js";
import { t } from "./text.js";
import { createBreakEvenChart } from "./cvp.js";

export function createWorksheet() {
  const form = byId("worksheet-form");
  const button = byId("check-answers");
  const status = byId("answer-status");
  const questions = byId("questions");
  const fields = new Map();
  const showChart = createBreakEvenChart();
  let lessonId;
  let pending;

  function cancel() {
    pending?.abort();
    pending = undefined;
    button.disabled = false;
  }

  function renderQuestion(question) {
    const card = element("div", undefined, "question");
    const label = element("label", question.prompt, "question-prompt");
    const fieldId = "question-" + question.id;
    label.htmlFor = fieldId;
    const inputRow = element("div", undefined, "question-input");
    const input = element(question.options ? "select" : "input");
    if (question.options) {
      input.append(new Option(t("選んでください"), ""), ...question.options.map(option => new Option(option)));
    } else {
      input.inputMode = "decimal";
      input.maxLength = 128;
      input.autocomplete = "off";
      if (question.unit) input.setAttribute("aria-description", t("単位 {0}", question.unit));
    }
    input.id = fieldId;
    input.dataset.testid = fieldId;
    inputRow.append(input);
    if (question.unit) inputRow.append(element("span", question.unit));
    const feedback = element("p", undefined, "question-feedback");
    feedback.id = "answer-" + question.id;
    feedback.hidden = true;
    feedback.dataset.testid = feedback.id;
    input.setAttribute("aria-describedby", feedback.id);
    input.addEventListener("input", () => {
      cancel();
      status.textContent = "";
      feedback.hidden = true;
    });
    fields.set(question.id, { input, feedback, question });
    card.append(label, inputRow, feedback);
    return card;
  }

  form.addEventListener("submit", async event => {
    event.preventDefault();
    cancel();
    const answers = Object.fromEntries([...fields].flatMap(([id, { input }]) =>
      input.value.trim() ? [[id, input.value.trim()]] : []));
    if (Object.keys(answers).length === 0) {
      status.textContent = t("回答を入力してください。");
      return;
    }

    const request = new AbortController();
    pending = request;
    button.disabled = true;
    status.textContent = t("答えを確認しています。");
    try {
      const response = await fetch("/api/lessons/" + encodeURIComponent(lessonId) + "/answers", {
        method: "POST",
        headers: jsonHeaders,
        body: JSON.stringify({ answers }),
        signal: request.signal,
      });
      const result = await response.json();
      if (request.signal.aborted) return;
      if (!response.ok) {
        status.textContent = result.message ?? t("答え合わせができませんでした。");
        return;
      }
      for (const item of result.answers) {
        const { feedback, question } = fields.get(item.id);
        const answer = question.options ? item.answer : formatAmount(item.answer);
        // A value and its unit: "141,000円" in Japanese, "141,000 yen" in English.
        const value = question.unit ? t("{0}{1}", answer, question.unit) : answer;
        const title = item.correct ? t("正解") : t("正答 {0}", value);
        feedback.replaceChildren(element("strong", title), element("span", item.explanation));
        feedback.dataset.correct = String(item.correct);
        feedback.hidden = false;
      }
      const correct = result.answers.filter(item => item.correct).length;
      status.textContent = t("{1}問中 {0}問正解", correct, result.answers.length);
    } catch {
      if (!request.signal.aborted) status.textContent = t("答え合わせができませんでした。");
    } finally {
      if (pending === request) {
        pending = undefined;
        button.disabled = false;
      }
    }
  });

  return {
    open(lesson) {
      cancel();
      lessonId = lesson.id;
      fields.clear();
      questions.replaceChildren(...(lesson.questions ?? []).map(renderQuestion));
      status.textContent = "";
      byId("worksheet").hidden = fields.size === 0;
      byId("worksheet-nav").hidden = fields.size === 0;
      void showChart(lesson.breakEven, lesson.id);
    },
  };
}
