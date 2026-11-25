// The learner's number culture, served by the host as a module (/number-culture.js) so it is known before any page
// script runs. The host reads typed numbers with the same symbols.
import { culture } from "./number-culture.js";

export const byId = id => document.getElementById(id);

export function element(tag, text, className) {
  const node = document.createElement(tag);
  if (text !== undefined) node.textContent = text;
  if (className) node.className = className;
  return node;
}

// Requests that carry typed numbers name the culture this page showed, so the host reads them the same way even if
// another tab has chosen a different culture since.
export const jsonHeaders = { "Content-Type": "application/json", "Number-Culture": culture.name };

// Numbers arrive as canonical decimal text such as "-1234.5" and are written as text, with the host's sign and
// separators. A group separator goes where the digits on its right fill the first group size and then whole groups
// of the second size, as in .NET's NumberGroupSizes (a second size of 0 ends the grouping).
const [first, rest = first] = culture.groupSizes;
const groupPattern = first === 0 ? undefined
  : new RegExp(rest === 0 ? `\\B(?=\\d{${first}}$)` : `\\B(?=(?:\\d{${rest}})*\\d{${first}}$)`, "g");

export function formatNumber(text) {
  const negative = text.startsWith("-");
  const [whole, fraction] = (negative ? text.slice(1) : text).split(".");
  const grouped = groupPattern ? whole.replace(groupPattern, () => culture.groupSeparator) : whole;
  return `${negative ? culture.negativeSign : ""}${grouped}${fraction === undefined ? "" : `${culture.decimalSeparator}${fraction}`}`;
}

// Core's integer amounts, and quantities that arrive as JSON numbers.
export const formatAmount = amount => formatNumber(String(amount));

// Minor units at a scale as canonical decimal text, such as ("-123457", 4) to "-12.3457".
export function decimalText(amount, scale) {
  if (scale === 0) return amount;
  const sign = amount.startsWith("-") ? "-" : "";
  const digits = amount.slice(sign.length).padStart(scale + 1, "0");
  return `${sign}${digits.slice(0, -scale)}.${digits.slice(-scale)}`;
}

export const formatMinor = (amount, scale) => formatNumber(decimalText(amount, scale));

// Canonical decimal text, such as a lesson's default rate, as the learner would type it in the culture.
export function inputNumber(text) {
  const negative = text.startsWith("-");
  return `${negative ? culture.negativeSign : ""}${(negative ? text.slice(1) : text).replace(".", culture.decimalSeparator)}`;
}
