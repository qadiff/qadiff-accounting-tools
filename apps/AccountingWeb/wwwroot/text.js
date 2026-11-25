// The pages are written in Japanese, in their HTML and scripts. For another language the host sends a dictionary from
// each Japanese text to its translation (/message-language.js, which follows the message-language cookie). t() looks
// up a text, and this module translates the page's HTML when it loads. The lessons and the host's own messages arrive
// from the host already in the learner's language, as every request names it (dom.js).
import { dictionary, language } from "./message-language.js";

// A text in the learner's language, with {0}, {1}, ... replaced by the values.
export function t(japanese, ...values) {
  return (dictionary[japanese] ?? japanese).replace(/\{(\d)\}/g, (match, index) => `${values[index]}`);
}

// The HTML's texts and the attributes that are read or shown, including those in templates. A text is looked up
// without its surrounding white space and with inner white space collapsed, as the dictionary has it.
const japanese = /[\u2e80-\u9fff\uf900-\ufaff\uff00-\uffef]/;
const attributes = ["aria-label", "aria-description", "title", "placeholder", "content", "alt"];

function translate(root) {
  const walker = document.createTreeWalker(root, NodeFilter.SHOW_TEXT);
  for (let node = walker.nextNode(); node; node = walker.nextNode()) {
    const text = node.textContent.trim();
    if (japanese.test(text)) node.textContent = node.textContent.replace(text, () => t(text.replace(/\s+/g, " ")));
  }
  for (const element of root.querySelectorAll(attributes.map(name => `[${name}]`).join(", "))) {
    for (const name of attributes) {
      const value = element.getAttribute(name);
      if (value && japanese.test(value)) element.setAttribute(name, t(value.replace(/\s+/g, " ").trim()));
    }
  }
  for (const template of root.querySelectorAll("template")) translate(template.content);
}

document.documentElement.lang = language.name;
if (Object.keys(dictionary).length > 0) translate(document.documentElement);
