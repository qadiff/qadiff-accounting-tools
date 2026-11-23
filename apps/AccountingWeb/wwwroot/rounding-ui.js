export const settingsApi = "/api/settings/rounding";

const modeLabels = {
  halfAwayFromZero: "四捨五入",
  ceiling: "切り上げ（＋∞方向）",
  floor: "切り下げ（−∞方向）",
  towardZero: "切り捨て",
  awayFromZero: "絶対値を切り上げ",
};

export function describeRounding({ mode, scale, basis }) {
  const digits = scale === 0 ? "整数" : "小数" + scale + "桁";
  const timing = basis === "line" ? "明細ごと" : "合計後";
  return [modeLabels[mode], digits, timing].join(" · ");
}

export function formatMinorAmount(amount, scale) {
  if (scale === 0) return amount;
  const sign = amount.startsWith("-") ? "-" : "";
  const digits = amount.slice(sign.length).padStart(scale + 1, "0");
  return sign + digits.slice(0, -scale) + "." + digits.slice(-scale);
}

export async function readJson(url, method = "GET", body) {
  const options = { method, cache: "no-store" };
  if (body !== undefined) {
    options.headers = { "Content-Type": "application/json" };
    options.body = JSON.stringify(body);
  }
  const response = await fetch(url, options).catch(() => {
    throw new Error("通信に失敗しました。もう一度お試しください。");
  });
  const data = await response.json().catch(() => null);
  if (!response.ok || data === null) {
    const error = new Error(data?.message ?? "通信に失敗しました。もう一度お試しください。");
    error.code = data?.code;
    throw error;
  }
  return data;
}
