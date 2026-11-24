import { byId, formatAmount } from "./dom.js";

// Core's calculateCostVolumeProfit supplies every amount (sales, total cost, profit, maximum, break-even).
// Number() below only turns Core's values into canvas pixel positions.
export function createBreakEvenChart() {
  const area = byId("break-even");
  const slider = byId("cvp-quantity");
  const canvas = byId("cvp-chart");
  let table;
  let request;

  function draw(row) {
    const context = canvas.getContext("2d");
    if (!context) return;
    const { rows, maxAmount, breakEven } = table;
    const first = rows[0];
    const last = rows.at(-1);
    const left = 83;
    const baseline = canvas.height - 37;
    const width = canvas.width - left - 38;
    const height = baseline - 24;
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
    for (let step = 0; step <= 4; step++) {
      const top = baseline - step / 4 * height;
      line("#dbe5de", left, top, left + width, top);
      const volume = rows[Math.round(step / 4 * (rows.length - 1))].quantity;
      line("#dbe5de", x(volume), 24, x(volume), baseline);
      context.fillText(formatAmount(volume) + (step === 4 ? " 個" : ""), x(volume) - 12, baseline + 22);
    }
    context.fillText(formatAmount(first.sales), 4, y(first.sales) + 4);
    context.fillText(formatAmount(maxAmount), 4, y(maxAmount) + 4);
    line("#50665e", left, 24, left, baseline);
    context.fillText("円", 4, 15);
    context.lineWidth = 3;
    line("#14624f", x(first.quantity), y(first.sales), x(last.quantity), y(last.sales));
    line("#b35c21", x(first.quantity), y(first.totalCost), x(last.quantity), y(last.totalCost));
    context.lineWidth = 1;
    line("#50665e", x(row.quantity), baseline, x(row.quantity), Math.min(y(row.sales), y(row.totalCost)));
    if (breakEven) {
      const at = fraction => Number(fraction.amount) / 10 ** fraction.scale;
      if (at(breakEven.quantity) <= last.quantity) {
        context.beginPath();
        context.fillStyle = "#192f29";
        context.arc(x(at(breakEven.quantity)), y(at(breakEven.sales)), 5, 0, 2 * Math.PI);
        context.fill();
      }
    }
  }

  function update() {
    const row = table?.rows[slider.value];
    if (!row) return;
    byId("cvp-volume").textContent = formatAmount(row.quantity) + " 個";
    byId("cvp-sales").textContent = formatAmount(row.sales) + " 円";
    byId("cvp-cost").textContent = formatAmount(row.totalCost) + " 円";
    byId("cvp-profit").textContent = formatAmount(row.profit) + " 円";
    byId("cvp-profit").classList.toggle("negative", row.profit.startsWith("-"));
    draw(row);
  }
  slider.addEventListener("input", update);

  return async (chart, lessonId) => {
    request?.abort();
    request = undefined;
    table = undefined;
    area.hidden = !chart;
    if (!chart) return;
    slider.max = chart.maxQuantity;
    slider.value = "0";
    const current = new AbortController();
    request = current;
    try {
      const response = await fetch("/api/lessons/" + encodeURIComponent(lessonId) + "/break-even", { signal: current.signal });
      if (!response.ok || request !== current) return;
      const loaded = await response.json();
      if (request !== current) return;
      table = loaded;
      update();
    } catch {
      // The table stays empty; the next lesson selection requests it again.
    }
  };
}
