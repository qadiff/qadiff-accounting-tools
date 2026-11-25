import { byId, element, inputNumber, jsonHeaders } from "./dom.js";
import { t } from "./text.js";
import { displayReport } from "./registers-report.js";

const debtFields = {
  opening: ["party", "amount", "due"],
  invoice: ["party", "amount", "due", "offset"],
  payment: ["party", "amount", "offset"],
  credit: ["party", "amount", "offset"],
};
const modes = {
  receivables: {
    title: t("売掛金補助元帳"), item: t("請求ID"), controls: [["accounts-receivable", t("売掛金")]],
    note: t("取引先と請求を指定して入金・減額を消し込みます。"),
    kinds: debtFields,
  },
  payables: {
    title: t("買掛金補助元帳"), item: t("請求ID"), controls: [["accounts-payable", t("買掛金")]],
    note: t("仕入先と請求を指定して支払・減額を消し込みます。"),
    kinds: debtFields,
  },
  inventory: {
    title: t("在庫台帳"), item: t("品目ID"), controls: [["inventory", t("在庫")]],
    note: t("受入時に原価総額を入力します。数量は小数6桁まで扱い、払出原価は累計を四捨五入して差額を配分します。"),
    kinds: { opening: ["quantity", "amount"], receipt: ["quantity", "amount", "offset"], issue: ["quantity", "offset"] },
  },
  assets: {
    title: t("固定資産台帳"), item: t("資産ID"),
    controls: [["fixed-asset-cost", t("固定資産取得原価")], ["accumulated-depreciation", t("減価償却累計額")]],
    note: t("定額法で期間ごとの償却を計算します。耐用期間と償却する期間数を同じ単位で指定してください。"),
    kinds: {
      opening: ["amount", "residual", "life", "accumulated", "periods"],
      acquire: ["amount", "residual", "life", "offset"],
      depreciate: ["periods", "offset"],
      dispose: ["amount", "proceeds", "offset"],
    },
  },
};
const kinds = {
  opening: t("期首残高"), invoice: t("請求"), payment: t("決済"), credit: t("減額"), receipt: t("受入"), issue: t("払出"),
  acquire: t("取得"), depreciate: t("償却"), dispose: t("売却・除却"),
};
const inputs = {
  id: [t("取引ID"), "text"], date: [t("日付"), "date"], party: [t("取引先ID"), "text"],
  amount: [t("金額"), "decimal"], quantity: [t("数量"), "decimal"], due: [t("期日（任意）"), "date", true],
  offset: [t("相手勘定ID（任意）"), "text", true], residual: [t("残存価額"), "decimal"],
  life: [t("耐用期間数"), "integer"], periods: [t("償却期間数"), "integer"],
  accumulated: [t("期首の償却累計額"), "decimal"], proceeds: [t("売却代金（除却のみは0）"), "decimal"],
};

const example = (kind, date, item, fields) => ({ kind, date: `2026-${date}`, item, ...fields });
const examples = {
  receivables: [
    example("opening", "04-01", "INV-A", { party: t("A社"), amount: "15000", due: "2026-04-10" }),
    example("invoice", "04-10", "INV-B", { party: t("B社"), amount: "24000", due: "2026-05-10" }),
    example("payment", "04-18", "INV-A", { party: t("A社"), amount: "5000" }),
  ],
  payables: [
    example("opening", "04-01", "PO-A", { party: t("A商店"), amount: "10000" }),
    example("invoice", "04-02", "PO-B", { party: t("B商店"), amount: "6000" }),
    example("payment", "04-10", "PO-A", { party: t("A商店"), amount: "4000" }),
    example("credit", "04-15", "PO-B", { party: t("B商店"), amount: "1000" }),
  ],
  inventory: [
    example("opening", "04-01", "SKU-A", { quantity: "3", amount: "100" }),
    example("receipt", "04-05", "SKU-A", { quantity: "2", amount: "100" }),
    example("receipt", "04-05", "SKU-B", { quantity: inputNumber("1.5"), amount: "60" }),
    example("issue", "04-12", "SKU-A", { quantity: "3" }),
  ],
  assets: [
    example("opening", "04-01", "MACHINE-A", { amount: "110000", residual: "10000", life: 5, accumulated: "20000", periods: 1 }),
    example("acquire", "04-02", "MACHINE-B", { amount: "75000", residual: "0", life: 3 }),
    example("depreciate", "04-28", "MACHINE-A", { periods: 1 }),
    example("dispose", "04-30", "MACHINE-A", { amount: "55000", proceeds: "50000" }),
  ],
};

const nav = [...document.querySelectorAll("[data-register]")];
const initialMode = new URL(location.href).searchParams.get("register");
let mode = Object.hasOwn(modes, initialMode) ? initialMode : "receivables";
const states = new Map();
let state;
let result;
const limit = 200;

function update() {
  result = null;
  byId("register-output").hidden = true;
  byId("register-status").textContent = "";
}

function labeledInput(field, row) {
  let [label, type, optional] = inputs[field] ?? [modes[mode].item, "text"];
  if (field === "amount" && mode === "inventory") label = t("受入原価の総額");
  if (field === "amount" && mode === "assets") label = t("取得原価");
  if (field === "amount" && row.kind === "dispose") {
    label = t("除却する取得原価（全額なら空欄）");
    optional = true;
  }
  if (field === "periods" && row.kind === "opening") label = t("期首までの償却済期間数");

  const input = fieldInput(field, type, row[field], !optional);
  if (field === "periods" && row.kind === "opening") input.min = "0";
  input.addEventListener("input", () => {
    row[field] = read(input, type);
    update();
  });
  return labeled(label, input);
}

function fieldInput(field, type, value, required = false) {
  const input = element("input");
  input.type = type === "integer" ? "number" : type === "decimal" ? "text" : type;
  input.name = field;
  input.required = required;
  input.autocomplete = "off";
  input.value = value ?? "";
  if (type === "integer") {
    input.min = "1";
    input.max = "1200";
    input.step = "1";
  } else if (type === "decimal") {
    input.inputMode = "decimal";
    input.maxLength = 64;
  } else if (type === "text") {
    input.maxLength = 128;
  }
  return input;
}

// Decimal text is sent as typed; the host reads it in the learner's number culture.
function read(input, type) {
  return type === "integer" && input.value !== "" ? input.valueAsNumber : input.value;
}

function labeled(label, input) {
  const wrapper = element("label", label, "rate-field");
  wrapper.append(input);
  return wrapper;
}

function renderRow(row, index) {
  const group = element("fieldset", undefined, "register-row");
  group.append(element("legend", t("取引 {0}", index + 1)));
  const grid = element("div", undefined, "register-grid");
  const select = element("select");
  select.name = "kind";
  for (const key of Object.keys(modes[mode].kinds)) select.add(new Option(kinds[key], key));
  select.value = row.kind;
  const extras = element("div", undefined, "register-grid");
  const setFields = () => extras.replaceChildren(...modes[mode].kinds[row.kind].map(field => labeledInput(field, row)));
  select.addEventListener("change", () => {
    row.kind = select.value;
    setFields();
    update();
  });
  grid.append(labeledInput("id", row), labeledInput("date", row), labeled(t("種類"), select), labeledInput("item", row));
  setFields();
  const remove = element("button", t("削除"), "text-button");
  remove.type = "button";
  remove.setAttribute("aria-label", t("取引 {0} を削除", index + 1));
  remove.addEventListener("click", () => {
    state.rows.splice(index, 1);
    renderRows();
    (byId("register-rows").children[index]?.querySelector("input") ?? byId("register-add")).focus();
    update();
  });
  const actions = element("div", undefined, "register-toolbar");
  actions.append(remove);
  group.append(grid, extras, actions);
  return group;
}

function renderRows() {
  byId("register-rows").replaceChildren(...state.rows.map(renderRow));
  byId("register-add").disabled = state.rows.length >= limit;
}

function openMode(nextMode) {
  mode = nextMode;
  if (!states.has(mode)) {
    states.set(mode, { rows: [], unit: "JPY", scale: 0, asOf: "", method: "fifo", generalLedger: {}, counter: 0 });
  }
  state = states.get(mode);
  for (const button of nav) button.setAttribute("aria-pressed", String(button.dataset.register === mode));
  byId("register-title").textContent = modes[mode].title;
  byId("register-note").textContent = modes[mode].note;
  byId("register-unit").value = state.unit;
  byId("register-scale").value = state.scale;
  byId("register-as-of").value = state.asOf;
  byId("register-method").value = state.method;
  byId("register-method-label").hidden = mode !== "inventory";
  byId("register-gl").replaceChildren(...modes[mode].controls.map(([account, label]) => {
    const input = fieldInput(account, "decimal", state.generalLedger[account]);
    input.setAttribute("aria-describedby", "external-note");
    input.addEventListener("input", () => {
      state.generalLedger[account] = read(input, "decimal");
      update();
    });
    return labeled(label, input);
  }));
  renderRows();
  update();
}

function newId() {
  state.counter += 1;
  const candidate = `T-${String(state.counter).padStart(3, "0")}`;
  return state.rows.some(row => row.id === candidate) ? newId() : candidate;
}

for (const button of nav) button.addEventListener("click", () => openMode(button.dataset.register));
for (const [id, key] of [["register-unit", "unit"], ["register-scale", "scale"], ["register-as-of", "asOf"], ["register-method", "method"]]) {
  byId(id).addEventListener("input", event => {
    state[key] = key === "scale" ? event.target.valueAsNumber : event.target.value;
    update();
  });
}
byId("register-add").addEventListener("click", () => {
  const kind = Object.keys(modes[mode].kinds)[1];
  state.rows.push({ kind, id: newId() });
  const group = renderRow(state.rows.at(-1), state.rows.length - 1);
  byId("register-rows").append(group);
  byId("register-add").disabled = state.rows.length >= limit;
  group.querySelector("input[name='date']").focus();
  update();
});
byId("register-example").addEventListener("click", () => {
  Object.assign(state, { unit: "JPY", scale: 0, asOf: "2026-04-30", rows: [], generalLedger: {}, counter: 0 });
  state.rows = examples[mode].map(row => ({ ...row, id: newId() }));
  openMode(mode);
});

byId("register-form").addEventListener("submit", async event => {
  event.preventDefault();
  const payload = {
    register: mode,
    unit: state.unit,
    scale: state.scale,
    ...(state.asOf && { asOf: state.asOf }),
    ...(mode === "inventory" && { method: state.method }),
    events: state.rows.map(row => {
      const keys = ["id", "date", "kind", "item", ...modes[mode].kinds[row.kind]];
      return Object.fromEntries(keys.filter(key => row[key] !== undefined && row[key] !== "").map(key => [key, row[key]]));
    }),
    generalLedger: Object.fromEntries(Object.entries(state.generalLedger).filter(([, value]) => value !== "")),
  };
  const status = byId("register-status");
  update();
  status.textContent = t("計算しています。");
  byId("register-fields").disabled = true;
  for (const button of nav) button.disabled = true;
  try {
    const response = await fetch("/api/registers/calculate", {
      method: "POST",
      headers: jsonHeaders,
      body: JSON.stringify(payload),
    });
    const body = await response.json();
    if (!response.ok) {
      status.textContent = body.eventId ? `${body.eventId} — ${body.message}` : body.message;
      return;
    }
    const controlNames = new Map(modes[mode].controls);
    displayReport(body, controlNames, new Map(Object.entries(kinds)));
    byId("register-output").hidden = false;
    status.textContent = t("計算結果を表示しました。");
    result = { input: payload, result: body };
  } catch {
    status.textContent = t("計算結果を取得できませんでした。もう一度お試しください。");
  } finally {
    byId("register-fields").disabled = false;
    for (const button of nav) button.disabled = false;
  }
});

byId("register-download").addEventListener("click", () => {
  if (!result) return;
  const url = URL.createObjectURL(new Blob([JSON.stringify(result, null, 2)], { type: "application/json" }));
  const link = element("a");
  link.href = url;
  link.download = `register-${mode}.json`;
  link.click();
  setTimeout(() => URL.revokeObjectURL(url), 0);
});

openMode(mode);
