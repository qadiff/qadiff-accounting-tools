import { jsonHeaders, languageHeaders } from "./dom.js";
import { text } from "./messages.js";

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

export async function readJson(url, method = "GET", body) {
  const options = { method, cache: "no-store", headers: body === undefined ? languageHeaders : jsonHeaders };
  if (body !== undefined) options.body = JSON.stringify(body);
  const response = await fetch(url, options).catch(() => {
    throw new Error(text.networkFailed);
  });
  const data = await response.json().catch(() => null);
  if (!response.ok || data === null) {
    const error = new Error(data?.message ?? text.networkFailed);
    error.code = data?.code;
    throw error;
  }
  return data;
}
