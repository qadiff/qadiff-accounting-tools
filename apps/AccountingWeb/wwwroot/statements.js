import { byId, element, formatAmount } from "./dom.js";
import { t } from "./text.js";

function value(node, amount) {
  node.textContent = formatAmount(amount);
  node.classList.toggle("negative", amount.startsWith("-"));
  return node;
}

function amountRow(label, amount, { testId, className } = {}) {
  const row = element("tr", undefined, className);
  const heading = element("th", label);
  heading.scope = "row";
  const cell = value(element("td"), amount);
  if (testId) cell.dataset.testid = testId;
  row.append(heading, cell);
  return row;
}

function labelRow(label) {
  const row = element("tr", undefined, "section-label");
  const heading = element("th", label);
  heading.colSpan = 2;
  row.append(heading);
  return row;
}

function sectionRows(title, section, names, totalLabel, testId) {
  return [
    labelRow(title),
    ...section.lines.map(line => amountRow(names.get(line.account), line.amount, { className: "detail-line" })),
    amountRow(totalLabel, section.total, { className: "subtotal", testId }),
  ];
}

function bookTable(rows) {
  const table = element("table", undefined, "book-table");
  const body = element("tbody");
  body.append(...rows);
  table.append(body);
  return table;
}

export function openingTable(opening, names) {
  return bookTable(opening.map(line => {
    const row = amountRow(names.get(line.account), line.amount);
    const side = element("td", line.side === "debit" ? t("借方") : t("貸方"), "opening-side");
    row.insertBefore(side, row.lastElementChild);
    return row;
  }));
}

export function createReports() {
  const body = byId("report-body");
  const empty = byId("report-empty");
  const tabs = ["tab-pl", "tab-bs", "tab-cs"].map(byId);
  const panels = tabs.map(tab => byId(tab.getAttribute("aria-controls")));

  function select(index, focus = false) {
    tabs.forEach((tab, position) => {
      const selected = position === index;
      tab.setAttribute("aria-selected", selected);
      tab.tabIndex = selected ? 0 : -1;
      panels[position].hidden = !selected;
    });
    if (focus) tabs[index].focus();
  }

  tabs.forEach((tab, index) => {
    tab.addEventListener("click", () => select(index));
    tab.addEventListener("keydown", event => {
      const direction = { ArrowRight: 1, ArrowLeft: -1 }[event.key];
      let next;
      if (direction) next = (index + tabs.length + direction) % tabs.length;
      else if (event.key === "Home") next = 0;
      else if (event.key === "End") next = tabs.length - 1;
      else return;
      event.preventDefault();
      select(next, true);
    });
  });

  function show({ profitAndLoss: pl, balanceSheet: bs, cashFlow: cs }, worksheet, names) {
    value(byId("overview-income"), pl.netIncome);
    value(byId("overview-assets"), bs.assets.total);
    value(byId("overview-cash"), cs.closingCash);
    value(byId("link-income"), bs.periodNetIncome);
    value(byId("link-cash"), bs.cashAndEquivalents);
    panels[0].replaceChildren(bookTable([
      ...sectionRows(t("収益"), pl.revenue, names, t("収益合計"), "pl-revenue"),
      ...sectionRows(t("費用"), pl.expenses, names, t("費用合計"), "pl-expenses"),
      amountRow(t("当期純利益"), pl.netIncome, { className: "total", testId: "pl-net-income" }),
    ]));
    // The liabilities-and-equity total is Core's `liabilitiesAndEquity` from the worksheet, not a sum made here.
    const unclosedIncome = bs.openingUnclosedIncome === "0" ? []
      : [amountRow(t("期首の未振替損益"), bs.openingUnclosedIncome)];
    panels[1].replaceChildren(bookTable([
      ...sectionRows(t("資産"), bs.assets, names, t("資産合計"), "bs-assets"),
      ...sectionRows(t("負債"), bs.liabilities, names, t("負債合計"), "bs-liabilities"),
      ...sectionRows(t("純資産"), bs.equity, names, t("当期損益反映前の持分"), "bs-booked-equity"),
      ...unclosedIncome,
      amountRow(t("当期純利益（PLから）"), bs.periodNetIncome, { testId: "bs-period-net-income" }),
      amountRow(t("純資産合計"), bs.totalEquity, { className: "subtotal", testId: "bs-total-equity" }),
      amountRow(t("負債・純資産合計"), worksheet.liabilitiesAndEquity, { className: "total" }),
      amountRow(t("うち現金・預金"), bs.cashAndEquivalents, { testId: "bs-cash" }),
    ]));
    panels[2].replaceChildren(bookTable([
      amountRow(t("期首現金"), cs.openingCash, { testId: "cs-opening-cash" }),
      labelRow(t("現金の増減")),
      amountRow(t("営業活動"), cs.operating, { testId: "cs-operating" }),
      amountRow(t("投資活動"), cs.investing, { testId: "cs-investing" }),
      amountRow(t("財務活動"), cs.financing, { testId: "cs-financing" }),
      amountRow(t("現金の純増減"), cs.netChange, { className: "subtotal", testId: "cs-net-change" }),
      amountRow(t("期末現金"), cs.closingCash, { className: "total", testId: "cs-closing-cash" }),
    ]));
    empty.hidden = true;
    body.hidden = false;
  }

  return {
    show,
    hide(message) {
      empty.textContent = message;
      empty.hidden = false;
      body.hidden = true;
    },
    selectFirst() { select(0); },
  };
}
