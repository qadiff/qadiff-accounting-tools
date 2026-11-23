import { byId } from "./dom.js";
import { readJson, settingsApi } from "./rounding-ui.js";

const form = byId("rounding-form");
const fields = byId("rounding-fields");
const scale = byId("rounding-scale");
const mode = byId("rounding-mode");
const basis = byId("rounding-basis");
const status = byId("settings-status");
const retry = byId("reload-rounding");
const negativeExamples = {
  halfAwayFromZero: "−1.25を小数1桁にすると−1.3になります。",
  ceiling: "−1.25を小数1桁にすると−1.2になります。",
  floor: "−1.25を小数1桁にすると−1.3になります。",
  towardZero: "−1.25を小数1桁にすると−1.2になります。",
  awayFromZero: "−1.25を小数1桁にすると−1.3になります。",
};

function statusText(message, error = false) {
  status.textContent = message;
  status.classList.toggle("rate-error", error);
}

function explainChoice() {
  const digits = scale.valueAsNumber;
  const valid = Number.isInteger(digits) && digits >= 0 && digits <= 18;
  byId("scale-note").textContent = valid
    ? (digits === 0 ? "整数を残し" : "小数点以下" + digits + "桁を残し") +
      "、第" + (digits + 1) + "位以降で丸め方を判定します。"
    : "0〜18桁を指定できます。";
  byId("mode-note").textContent = negativeExamples[mode.value] ?? "";
}

function display({ mode: selectedMode, scale: digits, basis: timing }) {
  mode.value = selectedMode;
  scale.value = digits;
  basis.value = timing;
  explainChoice();
}

async function loadSettings() {
  fields.disabled = true;
  retry.hidden = true;
  statusText("設定を読み込んでいます。");
  try {
    display(await readJson(settingsApi));
    fields.disabled = false;
    statusText("");
  } catch (error) {
    statusText(error.message, true);
    retry.hidden = false;
  }
}

form.addEventListener("input", () => {
  explainChoice();
  statusText("");
});
form.addEventListener("submit", async event => {
  event.preventDefault();
  const setting = { mode: mode.value, scale: scale.valueAsNumber, basis: basis.value };
  fields.disabled = true;
  statusText("設定を保存しています。");
  try {
    display(await readJson(settingsApi, "PUT", setting));
    statusText("設定を保存しました。");
  } catch (error) {
    statusText(error.message, true);
  } finally {
    fields.disabled = false;
  }
});
retry.addEventListener("click", loadSettings);
void loadSettings();
