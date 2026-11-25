import { byId, formatNumber } from "./dom.js";
import { language } from "./message-language.js";
import { t } from "./text.js";
import { culture } from "./number-culture.js";
import { readJson, settingsApi } from "./rounding-ui.js";

const form = byId("rounding-form");
const fields = byId("rounding-fields");
const scale = byId("rounding-scale");
const mode = byId("rounding-mode");
const basis = byId("rounding-basis");
const status = byId("settings-status");
const retry = byId("reload-rounding");
const negativeExample = rounded => t("{0}を小数1桁にすると{1}になります。", formatNumber("-1.25"), formatNumber(rounded));
const negativeExamples = {
  halfAwayFromZero: negativeExample("-1.3"),
  ceiling: negativeExample("-1.2"),
  floor: negativeExample("-1.3"),
  towardZero: negativeExample("-1.2"),
  awayFromZero: negativeExample("-1.3"),
};

function statusText(message, error = false) {
  status.textContent = message;
  status.classList.toggle("rate-error", error);
}

function explainChoice() {
  const digits = scale.valueAsNumber;
  const valid = Number.isInteger(digits) && digits >= 0 && digits <= 18;
  byId("scale-note").textContent = valid
    ? (digits === 0 ? t("整数を残し、第{0}位以降で丸め方を判定します。", digits + 1)
      : t("小数点以下{0}桁を残し、第{1}位以降で丸め方を判定します。", digits, digits + 1))
    : t("0〜18桁を指定できます。");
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
  statusText(t("設定を読み込んでいます。"));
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
  statusText(t("設定を保存しています。"));
  try {
    display(await readJson(settingsApi, "PUT", setting));
    statusText(t("設定を保存しました。"));
  } catch (error) {
    statusText(error.message, true);
  } finally {
    fields.disabled = false;
  }
});
retry.addEventListener("click", loadSettings);
void loadSettings();

// The example's numbers are written in the culture.
byId("scale-example").textContent = t("円の仕訳に使う整数額は、0桁を指定して元の金額と率から計算します。例えば{0}を小数4桁に四捨五入すると{1}です。同じ値を整数へ直接四捨五入すると12です。", formatNumber("12.49995"), formatNumber("12.5000"));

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
  culture.supported.map(item => Object.assign(new Option(t("{0}（{1}）", item.example, item.displayName), item.name), {
    lang: item.name,
  })));
// Each language is named in itself.
choice("message-language", language.name,
  language.supported.map(item => Object.assign(new Option(item.displayName, item.name), { lang: item.name })));
