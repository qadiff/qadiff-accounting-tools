import { byId, formatAmount, languageHeaders } from "./dom.js";
import { t } from "./text.js";

// Core's calculateCostVolumeProfit supplies every amount (sales, total cost, profit, maximum, break-even).
// Number() below only turns Core's values into canvas pixel positions; the y axis uses Core's `ticks`.
export function createBreakEvenChart() {
  const area = byId("break-even");
  const slider = byId("cvp-quantity");
  const canvas = byId("cvp-chart");
  const body = byId("cvp-body");
  const error = byId("cvp-error");
  let table;
  let request;

  function draw(row) {
    const context = canvas.getContext("2d");
    if (!context) return;
    const { rows, maxAmount, ticks, breakEven } = table;
    const first = rows[0];
    const last = rows.at(-1);
    const left = 83;
    const top = 24;
    const baseline = canvas.height - 37;
    const width = canvas.width - left - 38;
    const height = baseline - top;
    const x = quantity => left + quantity / last.quantity * width;
    const y = amount => baseline - Number(amount) / Number(maxAmount) * height;
    const line = (color, x1, y1, x2, y2) => {
      context.strokeStyle = color;
      context.beginPath();
      context.moveTo(x1, y1);
      context.lineTo(x2, y2);
      context.stroke();
    };
    context.clearRect(0, 0, canvas.width, canvas.height);
    context.font = "14px system-ui, sans-serif";
    context.fillStyle = "#50665e";
    context.lineWidth = 1;
    // Horizontal grid lines and labels sit at Core's five ticks; the vertical ones at quarter positions of the rows.
    for (const tick of ticks) {
      line("#dbe5de", left, y(tick), left + width, y(tick));
      context.fillText(formatAmount(tick), 4, y(tick) + 4);
    }
    for (let step = 0; step <= 4; step++) {
      const position = step * (rows.length - 1);
      const volume = rows[(position - position % 4) / 4].quantity;
      line("#dbe5de", x(volume), top, x(volume), baseline);
      // The last label, with its unit, ends at its line so that it stays inside the chart.
      context.textAlign = step === 4 ? "right" : "left";
      context.fillText(step === 4 ? t("{0} 個", formatAmount(volume)) : formatAmount(volume),
        step === 4 ? x(volume) + 12 : x(volume) - 12, baseline + 22);
    }
    context.textAlign = "left";
    line("#50665e", left, top, left, baseline);
    context.fillText(t("円"), 4, 15);
    context.lineWidth = 3;
    line("#14624f", x(first.quantity), y(first.sales), x(last.quantity), y(last.sales));
    line("#b35c21", x(first.quantity), y(first.totalCost), x(last.quantity), y(last.totalCost));
    context.lineWidth = 1;
    line("#50665e", x(row.quantity), baseline, x(row.quantity), top);
    if (breakEven) {
      // Clipped to the plot area, so a break-even point outside the table is simply not visible.
      const at = fraction => Number(fraction.amount) / 10 ** fraction.scale;
      context.save();
      context.beginPath();
      context.rect(left, top, width, height);
      context.clip();
      context.beginPath();
      context.fillStyle = "#192f29";
      context.arc(x(at(breakEven.quantity)), y(at(breakEven.sales)), 5, 0, 2 * Math.PI);
      context.fill();
      context.restore();
    }
  }

  function update() {
    const row = table?.rows[slider.value];
    if (!row) return;
    byId("cvp-volume").textContent = t("{0} 個", formatAmount(row.quantity));
    byId("cvp-sales").textContent = t("{0} 円", formatAmount(row.sales));
    byId("cvp-cost").textContent = t("{0} 円", formatAmount(row.totalCost));
    byId("cvp-profit").textContent = t("{0} 円", formatAmount(row.profit));
    byId("cvp-profit").classList.toggle("negative", row.profit.startsWith("-"));
    draw(row);
  }
  slider.addEventListener("input", update);

  return async (chart, lessonId) => {
    request?.abort();
    request = undefined;
    table = undefined;
    area.hidden = !chart;
    // The previous lesson's chart, numbers and slider stay hidden until this lesson's table arrives.
    body.hidden = true;
    error.hidden = true;
    if (!chart) return;
    slider.max = chart.maxQuantity;
    slider.value = "0";
    const current = new AbortController();
    request = current;
    try {
      const response = await fetch("/api/lessons/" + encodeURIComponent(lessonId) + "/break-even", {
        headers: languageHeaders, signal: current.signal,
      });
      if (request !== current) return;
      if (!response.ok) throw new Error("No table");
      const loaded = await response.json();
      if (request !== current) return;
      table = loaded;
      body.hidden = false;
      update();
    } catch {
      if (request !== current) return;
      error.textContent = t("損益分岐図を読み込めませんでした。例題を選び直してください。");
      error.hidden = false;
    }
  };
}
