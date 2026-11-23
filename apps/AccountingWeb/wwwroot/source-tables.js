import { byId, element } from "./dom.js";

export function showSourceTables(lesson) {
  const container = byId("lesson-source-tables");
  const sources = lesson.sourceTables ?? [];
  container.hidden = sources.length === 0;
  container.replaceChildren(...sources.map(({ title, headers, rows }) => {
    const scroll = element("div", undefined, "scroll-table");
    const table = element("table", undefined, "book-table");
    table.createCaption().textContent = title;

    const heading = table.createTHead().insertRow();
    for (const label of headers) {
      const cell = element("th", label);
      cell.scope = "col";
      heading.append(cell);
    }

    const body = table.createTBody();
    for (const [label, ...values] of rows) {
      const row = body.insertRow();
      const cell = element("th", label);
      cell.scope = "row";
      row.append(cell, ...values.map(value => element("td", value)));
    }

    scroll.append(table);
    return scroll;
  }));
}
