import { jsonHeaders, languageHeaders } from "./dom.js";
import { t } from "./text.js";

export const settingsApi = "/api/settings/rounding";
const networkFailed = t("通信に失敗しました。もう一度お試しください。");

const modeLabels = {
  halfAwayFromZero: t("四捨五入"),
  ceiling: t("切り上げ（＋∞方向）"),
  floor: t("切り下げ（−∞方向）"),
  towardZero: t("切り捨て"),
  awayFromZero: t("絶対値を切り上げ"),
};

export function describeRounding({ mode, scale, basis }) {
  const digits = scale === 0 ? t("整数") : t("小数{0}桁", scale);
  const timing = basis === "line" ? t("明細ごと") : t("合計後");
  return [modeLabels[mode], digits, timing].join(" · ");
}

export async function readJson(url, method = "GET", body) {
  const options = { method, cache: "no-store", headers: body === undefined ? languageHeaders : jsonHeaders };
  if (body !== undefined) options.body = JSON.stringify(body);
  const response = await fetch(url, options).catch(() => {
    throw new Error(networkFailed);
  });
  const data = await response.json().catch(() => null);
  if (!response.ok || data === null) {
    const error = new Error(data?.message ?? networkFailed);
    error.code = data?.code;
    throw error;
  }
  return data;
}
