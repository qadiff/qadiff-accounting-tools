import { byId, formatNumber } from "./dom.js";
import { language } from "./message-language.js";
import { showMessage, text } from "./messages.js";
import { culture } from "./number-culture.js";
import { readJson, settingsApi } from "./rounding-ui.js";

const form = byId("rounding-form");
const fields = byId("rounding-fields");
const scale = byId("rounding-scale");
const mode = byId("rounding-mode");
const basis = byId("rounding-basis");
const status = byId("settings-status");
const retry = byId("reload-rounding");
const negativeExample = rounded => `${formatNumber("-1.25")}を小数1桁にすると${formatNumber(rounded)}になります。`;
const negativeExamples = {
  halfAwayFromZero: negativeExample("-1.3"),
  ceiling: negativeExample("-1.2"),
  floor: negativeExample("-1.3"),
  towardZero: negativeExample("-1.2"),
  awayFromZero: negativeExample("-1.3"),
};

function statusText(message, error = false) {
  showMessage(status, message);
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
  statusText(text.loadingSettings);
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
  statusText(text.savingSettings);
  try {
    display(await readJson(settingsApi, "PUT", setting));
    statusText(text.settingsSaved);
  } catch (error) {
    statusText(error.message, true);
  } finally {
    fields.disabled = false;
  }
});
retry.addEventListener("click", loadSettings);
void loadSettings();

// Example numbers in the page are written in the culture.
for (const node of document.querySelectorAll("[data-number]")) node.textContent = formatNumber(node.dataset.number);

// The number culture and the message language are this browser's own choices. Applying one stores its cookie and
// reloads this page, with the focus back on its picker; other pages use it when they next load.
function choice(name, current, options) {
  const picker = byId(name);
  picker.append(...options);
  picker.value = current;
  byId(`apply-${name}`).disabled = picker.disabled = options.length < 2;
  byId(`${name}-form`).addEventListener("submit", event => {
    event.preventDefault();
    const secure = location.protocol === "https:" ? "; secure" : "";
    document.cookie = `${name}=${encodeURIComponent(picker.value)}; path=/; max-age=31536000; samesite=lax${secure}`;
    history.replaceState(null, "", `#${name}`);
    location.reload();
  });
  if (location.hash === `#${name}`) picker.focus();
}

choice("number-culture", culture.name,
  culture.supported.map(item => new Option(`${item.example}（${item.displayName}）`, item.name)));
// Each language is named in itself.
choice("message-language", language.name,
  language.supported.map(item => Object.assign(new Option(item.displayName, item.name), { lang: item.name })));
