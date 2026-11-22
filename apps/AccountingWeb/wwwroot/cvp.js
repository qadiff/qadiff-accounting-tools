import { byId, formatAmount } from "./dom.js";

export function createBreakEvenChart() {
  const area = byId("break-even");
  const slider = byId("cvp-quantity");
  const canvas = byId("cvp-chart");
  let model;

  function draw(quantity, sales, cost) {
    const context = canvas.getContext("2d");
    if (!context) return;
    const { price, variableCost, fixedCost, limit } = model;
    const revenueAtLimit = price * limit;
    const costAtLimit = fixedCost + variableCost * limit;
    const maxAmount = revenueAtLimit > costAtLimit ? revenueAtLimit : costAtLimit;
    const left = 83;
    const baseline = canvas.height - 37;
    const width = canvas.width - left - 38;
    const height = baseline - 24;
    const x = value => left + Number(value) / Number(limit) * width;
    const y = value => baseline - Number(value) / Number(maxAmount) * height;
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
    for (let step = 0n; step <= 4n; step++) {
      const level = maxAmount * step / 4n;
      line("#dbe5de", left, y(level), left + width, y(level));
      context.fillText(formatAmount(level), 4, y(level) + 4);
      const volume = limit * step / 4n;
      line("#dbe5de", x(volume), 24, x(volume), baseline);
      const volumeLabel = formatAmount(volume) + (step === 4n ? " 個" : "");
      context.fillText(volumeLabel, x(volume) - 12, baseline + 22);
    }
    line("#50665e", left, 24, left, baseline);
    context.fillText("円", 4, 15);
    context.lineWidth = 3;
    line("#14624f", left, baseline, x(limit), y(revenueAtLimit));
    line("#b35c21", left, y(fixedCost), x(limit), y(costAtLimit));
    context.lineWidth = 1;
    line("#50665e", x(quantity), baseline, x(quantity), y(sales > cost ? sales : cost));
    const breakEven = Number(fixedCost) / Number(price - variableCost);
    if (breakEven <= Number(limit)) {
      context.beginPath();
      context.fillStyle = "#192f29";
      const horizontal = left + breakEven / Number(limit) * width;
      const vertical = baseline - breakEven * Number(price) / Number(maxAmount) * height;
      context.arc(horizontal, vertical, 5, 0, 2 * Math.PI);
      context.fill();
    }
  }

  function update() {
    const quantity = BigInt(slider.value);
    const sales = quantity * model.price;
    const cost = model.fixedCost + quantity * model.variableCost;
    byId("cvp-volume").textContent = formatAmount(quantity) + " 個";
    byId("cvp-sales").textContent = formatAmount(sales) + " 円";
    byId("cvp-cost").textContent = formatAmount(cost) + " 円";
    byId("cvp-profit").textContent = formatAmount(sales - cost) + " 円";
    byId("cvp-profit").classList.toggle("negative", sales < cost);
    draw(quantity, sales, cost);
  }
  slider.addEventListener("input", update);

  return chart => {
    area.hidden = !chart;
    if (!chart) return;
    model = {
      price: BigInt(chart.price), variableCost: BigInt(chart.variableCost),
      fixedCost: BigInt(chart.fixedCost), limit: BigInt(chart.maxQuantity),
    };
    slider.max = chart.maxQuantity;
    slider.value = "0";
    update();
  };
}
