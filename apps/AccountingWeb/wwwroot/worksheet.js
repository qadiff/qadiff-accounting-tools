import { byId, element, formatAmount, jsonHeaders } from "./dom.js";
import { showMessage, text } from "./messages.js";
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
      input.append(new Option("選んでください", ""), ...question.options.map(option => new Option(option)));
    } else {
      input.inputMode = "decimal";
      input.maxLength = 128;
      input.autocomplete = "off";
      if (question.unit) input.setAttribute("aria-description", "単位 " + question.unit);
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
      showMessage(status, text.enterAnswer);
      return;
    }

    const request = new AbortController();
    pending = request;
    button.disabled = true;
    showMessage(status, text.checkingAnswers);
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
        showMessage(status, result.message ?? text.checkFailed);
        return;
      }
      for (const item of result.answers) {
        const { feedback, question } = fields.get(item.id);
        const answer = question.options ? item.answer : formatAmount(item.answer);
        const title = showMessage(element("strong"), item.correct ? text.correct : text.correctAnswer);
        // The answer is the lesson's own text, an option or a number with its unit, and stays in Japanese.
        if (!item.correct) title.append(" ", Object.assign(element("span", `${answer}${question.unit ?? ""}`), { lang: "ja" }));
        feedback.replaceChildren(title, element("span", item.explanation));
        feedback.dataset.correct = String(item.correct);
        feedback.hidden = false;
      }
      const correct = result.answers.filter(item => item.correct).length;
      showMessage(status, text.score(correct, result.answers.length));
    } catch {
      if (!request.signal.aborted) showMessage(status, text.checkFailed);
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
