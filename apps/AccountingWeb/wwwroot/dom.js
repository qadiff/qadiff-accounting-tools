export const byId = id => document.getElementById(id);

export function element(tag, text, className) {
  const node = document.createElement(tag);
  if (text !== undefined) node.textContent = text;
  if (className) node.className = className;
  return node;
}

const yen = new Intl.NumberFormat("ja-JP");
// Intl.NumberFormat reads a canonical decimal string exactly, so no numeric conversion is needed.
export const formatAmount = amount => yen.format(amount);
