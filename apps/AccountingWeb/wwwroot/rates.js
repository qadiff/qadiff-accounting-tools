import { byId, decimalText, element, formatMinor, formatNumber, inputNumber } from "./dom.js";
import { showMessage, text } from "./messages.js";
import { describeRounding, readJson, settingsApi } from "./rounding-ui.js";

const rateForm = byId("rate-form");
const rateFields = byId("rate-fields");
const rateOutput = byId("rate-output");
const rateStatus = byId("rate-status");
const exerciseForm = byId("rate-exercise-form");
const exerciseFields = byId("rate-exercise-fields");
const exercise = byId("rate-exercise");
const answerInput = byId("rate-answer");
const exerciseOutput = byId("rate-exercise-output");
const answerStatus = byId("rate-answer-status");
let settings;
let exercises = [];
let calculationRecord;
// The default rate in the page is canonical text; show it as the learner's culture writes it.
byId("rate-percentage").value = inputNumber(byId("rate-percentage").defaultValue);

function statusText(node, message, error = false) {
  showMessage(node, message);
  node.classList.toggle("rate-error", error);
}

function showCurrent(snapshot) {
  if (settings && snapshot.revision < settings.revision) return;
  if (settings && snapshot.revision !== settings.revision) {
    answerInput.value = "";
    exerciseOutput.hidden = true;
    statusText(answerStatus, "");
  }
  settings = snapshot;
  // The settings are described with the page's labels, not in the message language of the loading message.
  const description = byId("rate-settings");
  description.removeAttribute("lang");
  description.textContent = describeRounding(snapshot);
}

function describeSteps(target, data) {
  const summary = element("p",
    describeRounding(data.settings) + "（設定版 " + data.settings.revision + "）", "field-note");
  const steps = data.steps.map(({ input, result }, index) => {
    const block = element("div", undefined, "rate-step");
    const label = data.settings.basis === "line" ? "明細 " + (index + 1) : "合計";
    const values = element("dl");
    const { exactNumerator, exactDenominator } = result;
    const exact = /^10*$/.test(exactDenominator)
      ? formatNumber(decimalText(exactNumerator, exactDenominator.length - 1).replace(/(\.\d*?)0+$/, "$1").replace(/\.$/, ""))
      : `${formatNumber(exactNumerator)} / ${formatNumber(exactDenominator)}`;
    const lines = [
      ["元の金額", formatMinor(input.amount, input.sourceScale)],
      ["割合", `${formatNumber(data.percentage)}％`],
      ["丸め前", exact],
      ["丸め後", formatMinor(result.amount, result.scale)],
    ];
    for (const [title, value] of lines) {
      const row = element("div");
      row.append(element("dt", title), element("dd", value));
      values.append(row);
    }
    block.append(element("h3", label), values);
    return block;
  });
  target.replaceChildren(summary, ...steps);
}

function openExercise() {
  const selected = exercises.find(item => item.id === exercise.value);
  if (!selected) return;
  byId("rate-prompt").textContent = selected.prompt;
  answerInput.value = "";
  exerciseOutput.hidden = true;
  statusText(answerStatus, "");
}

rateForm.addEventListener("input", () => {
  calculationRecord = undefined;
  rateOutput.hidden = true;
  statusText(rateStatus, "");
});
rateForm.addEventListener("submit", async event => {
  event.preventDefault();
  const amounts = byId("rate-amounts").value.split(/\r?\n/).map(line => line.trim()).filter(Boolean);
  const percentage = byId("rate-percentage").value;
  rateFields.disabled = true;
  calculationRecord = undefined;
  rateOutput.hidden = true;
  statusText(rateStatus, text.calculating);
  try {
    const data = await readJson("/api/rates/calculate", "POST", { amounts, percentage });
    showCurrent(data.settings);
    byId("rate-result").textContent = formatMinor(data.result.amount, data.result.scale);
    describeSteps(byId("rate-calculation-detail"), data);
    calculationRecord = data;
    rateOutput.hidden = false;
    statusText(rateStatus, "");
  } catch (error) {
    statusText(rateStatus, error.message, true);
  } finally {
    rateFields.disabled = false;
  }
});

byId("download-rate").addEventListener("click", () => {
  if (!calculationRecord) return;
  const contents = JSON.stringify(calculationRecord, null, 2) + "\n";
  const url = URL.createObjectURL(new Blob([contents], { type: "application/json" }));
  const link = element("a");
  link.href = url;
  link.download = "qadiff-rate-calculation.json";
  link.click();
  setTimeout(() => URL.revokeObjectURL(url), 0);
});

exercise.addEventListener("change", openExercise);
answerInput.addEventListener("input", () => {
  exerciseOutput.hidden = true;
  statusText(answerStatus, "");
});
exerciseForm.addEventListener("submit", async event => {
  event.preventDefault();
  const request = { answer: answerInput.value, revision: settings.revision };
  exerciseFields.disabled = true;
  exerciseOutput.hidden = true;
  statusText(answerStatus, text.checkingAnswers);
  try {
    const data = await readJson("/api/rates/exercises/" + encodeURIComponent(exercise.value) + "/check", "POST", request);
    if (data.settings.revision < settings.revision) {
      statusText(answerStatus, text.settingsChanged, true);
      return;
    }
    showCurrent(data.settings);
    const feedback = byId("rate-answer-result");
    feedback.dataset.correct = data.correct;
    showMessage(feedback, data.correct ? text.correct : text.incorrectRate);
    byId("rate-expected").textContent = formatMinor(data.result.amount, data.result.scale);
    describeSteps(byId("rate-answer-detail"), data);
    exerciseOutput.hidden = false;
    statusText(answerStatus, "");
  } catch (error) {
    if (error.code === "SETTINGS_CHANGED") {
      try {
        showCurrent(await readJson(settingsApi));
      } catch (refreshError) {
        statusText(answerStatus, refreshError.message, true);
        return;
      }
    }
    statusText(answerStatus, error.message, true);
  } finally {
    exerciseFields.disabled = false;
  }
});

async function load() {
  statusText(byId("rate-settings"), text.loadingSettings);
  try {
    const [snapshot, lessons] = await Promise.all([readJson(settingsApi), readJson("/api/rates/exercises")]);
    showCurrent(snapshot);
    exercises = lessons;
    exercise.replaceChildren(...exercises.map(item => new Option(item.title, item.id)));
    openExercise();
    rateFields.disabled = false;
    exerciseFields.disabled = false;
  } catch (error) {
    statusText(byId("rate-settings"), error.message, true);
  }
}

void load();
