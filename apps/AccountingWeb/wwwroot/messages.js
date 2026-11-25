// The messages the pages show the learner, in Japanese and English: progress, errors, the results of checks and empty
// states. Labels, headings and lessons stay in Japanese. The host chose the learner's message language for this page
// (/message-language.js, from the message-language cookie) and writes its own messages in it too, as every request
// names it (dom.js).
import { language } from "./message-language.js";

const catalog = {
  // Loading and calculating
  loadingTopics: { ja: "練習テーマを読み込んでいます。", en: "Loading the practice topics…" },
  topicsUnavailable: { ja: "練習テーマを読み込めませんでした。", en: "The practice topics could not be loaded." },
  calculating: { ja: "計算しています。", en: "Calculating…" },
  resultShown: { ja: "計算結果を表示しました。", en: "The results are shown below." },
  resultUnavailable: {
    ja: "計算結果を取得できませんでした。もう一度お試しください。", en: "The results could not be retrieved. Try again.",
  },
  networkFailed: { ja: "通信に失敗しました。もう一度お試しください。", en: "The connection failed. Try again." },
  noRows: { ja: "該当する明細はありません。", en: "There are no matching items." },
  noLessons: { ja: "該当する教材がありません。", en: "No lessons match." },

  // Journal, statements and books
  totalsCalculating: { ja: "借方・貸方の合計を計算しています", en: "Calculating the debit and credit totals…" },
  totals: { ja: (debit, credit) => `借方 ${debit} ／ 貸方 ${credit}`, en: (debit, credit) => `Debit ${debit} / Credit ${credit}` },
  totalsFailed: { ja: "借方・貸方の合計を計算できませんでした", en: "The debit and credit totals could not be calculated" },
  checkAccountsAndAmounts: { ja: "科目と金額を確認してください", en: "Check the accounts and amounts" },
  noEntriesUseOpening: {
    ja: "仕訳がない場合は期首残高で計算します。", en: "With no entries, the statements are calculated from the opening balances.",
  },
  calculatedByQuestions: { ja: "この例題は確認問題で計算します。", en: "This example is worked through in the review questions." },
  journalChanged: {
    ja: "仕訳を変更しました。財務3表を再計算してください。", en: "The journal has changed. Calculate the financial statements again.",
  },
  statementsCalculating: {
    ja: "入力した仕訳から財務3表を計算しています。", en: "Calculating the financial statements from the journal…",
  },
  statementsUpdated: { ja: "3表を更新しました。", en: "The financial statements have been updated." },
  reviewEntries: { ja: "仕訳を見直してから、もう一度計算してください。", en: "Review the entries, then calculate again." },
  statementsFailed: { ja: "財務3表を計算できませんでした。", en: "The financial statements could not be calculated." },
  statementsUnavailable: { ja: "財務3表を表示できませんでした。", en: "The financial statements could not be shown." },
  matchesExample: { ja: "例題の仕訳と一致しました。", en: "The journal matches the example." },
  differsFromExample: {
    ja: "例題の仕訳と異なります。勘定科目・貸借・金額・CS区分を見比べてください。",
    en: "The journal differs from the example. Compare the accounts, debit/credit sides, amounts and cash flow activities.",
  },
  noTrialBalance: { ja: "試算表に表示する残高・仕訳はありません。", en: "There are no balances or entries to show." },
  zeroBalances: { ja: "残高は0円です。", en: "All balances are 0 yen." },

  // Closing and the allowance
  closingCalculating: { ja: "締切仕訳を計算しています。", en: "Calculating the closing entries…" },
  closingCalculated: {
    ja: "締切仕訳と翌期首の残高を計算しました。",
    en: "The closing entries and next period's opening balances have been calculated.",
  },
  closingFailed: { ja: "締切を実行できませんでした。", en: "The period could not be closed." },
  closingUnavailable: {
    ja: "締切の結果を取得できませんでした。もう一度お試しください。", en: "The closing results could not be retrieved. Try again.",
  },
  allowanceCalculating: {
    ja: "必要な引当額と差額を計算しています。", en: "Calculating the required allowance and the difference…",
  },
  allowanceFailed: { ja: "引当額を計算できませんでした。", en: "The allowance could not be calculated." },
  allowanceProposed: { ja: "差額の仕訳案を作成しました。", en: "A draft entry for the difference is ready." },
  allowanceUnchanged: { ja: "調整額は0円です。", en: "The adjustment is 0 yen." },
  allowanceAdded: { ja: "決算整理仕訳に追加しました。", en: "Added to the adjusting entries." },
  breakEvenUnavailable: {
    ja: "損益分岐図を読み込めませんでした。例題を選び直してください。",
    en: "The break-even chart could not be loaded. Choose the example again.",
  },

  // Questions, rates and settings
  enterAnswer: { ja: "回答を入力してください。", en: "Enter at least one answer." },
  checkingAnswers: { ja: "答えを確認しています。", en: "Checking the answers…" },
  checkFailed: { ja: "答え合わせができませんでした。", en: "The answers could not be checked." },
  correct: { ja: "正解", en: "Correct" },
  correctAnswer: { ja: "正答", en: "Correct answer:" },
  score: { ja: (correct, total) => `${total}問中 ${correct}問正解`, en: (correct, total) => `${correct} of ${total} correct` },
  incorrectRate: { ja: "不正解 · この設定での正答", en: "Incorrect · the correct answer with these settings" },
  settingsChanged: {
    ja: "丸め設定が変更されました。最新の設定で解き直してください。",
    en: "The rounding settings have changed. Solve the exercise again with the current settings.",
  },
  loadingSettings: { ja: "設定を読み込んでいます。", en: "Loading the settings…" },
  savingSettings: { ja: "設定を保存しています。", en: "Saving the settings…" },
  settingsSaved: { ja: "設定を保存しました。", en: "The settings have been saved." },
};

export const text = Object.fromEntries(Object.entries(catalog).map(([key, message]) => [key, message[language.name]]));

// Shows a message and marks its language, so a screen reader reads an English message in a Japanese page as English.
export function showMessage(node, message) {
  node.textContent = message;
  node.lang = language.name;
  return node;
}
