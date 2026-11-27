# Change log

## One header and a shared layout for Accounting Web — 2026-11-28

- Every page has the same header: the brand, then 仕訳と財務3表, 補助簿・台帳, 割合計算, 計算設定 and C# SDK in one style. A green bar marks the current page and a grey bar the hovered link, each on a full-width line. The links sit beside the brand where they fit and otherwise move below it together. Up to 33rem, and in English up to 60rem, they form two rows in three columns, with a line under the first row. The worksheet page's links to its sections (仕訳帳, 財務3表, 決算と繰越, 確認問題, 解説) moved into the lesson banner. The rates and settings pages gain the missing link to the registers.
- `styles.css` is rebuilt on tokens:
  - a 4px spacing scale;
  - text at 12, 14, 16 and 20 px plus the titles and 13 px for tables;
  - three radii;
  - one field and button height.

  The header, page titles, content and footer share one 80rem width and left edge, and the tool pages are no longer centred at 70rem. The work panels sit side by side from 80rem (1280 px), up from 1220 px, with more width for the journal. The page title is smaller. Field borders have 3:1 contrast.
- Shared looks for parts with the same job:
  - outlined panels for things to fill in, and filled tiles for figures and notes;
  - one segmented control for the grade filter and the register choice;
  - the same bars for the current and the hovered tab in the header and the statements.

  Register transactions look like journal entries and keep their fields in the same four columns. Cards side by side on the rates and settings pages have equal heights. The settings page's note keeps its own height.
- Fixes:
  - Register inputs no longer inherit their label's bold weight.
  - The closing account list box is styled like the other fields.
  - Numbers in scrolling tables no longer break across lines, and register reports scroll sideways on a phone instead. The closing and allowance tables still fit a phone's width.
  - A journal line on a phone gives the amount half the width.
- New `ui.json` entry: このテーマの内容 (In this lesson).

## C# SDK guide on the Web — 2026-11-27

- Add `/sdk.html` to the page navigation. The Japanese and English guide covers project setup, trial-balance calculation, candidate checking, financial statements, rounding, closing and exception handling.
- Use .NET's `RegionInfo` to look up the yen code in the guide and share one unit definition throughout the examples. Set the scale explicitly as part of that definition.
- Let the shared navigation wrap below the brand on narrow screens so the SDK link and longer English labels fit.

## 0.1.0 working tree — natural English and gradeable options — 2026-11-26

- `translations/en`: 671 English texts reworded, all checked against the Japanese:
  - 37 glossary entries (options and terms), 10 page texts and 624 lesson texts.
  - Choice options:
    - wrong terms: "Write off the entire receivable" becomes "Derecognize the entire receivable", and "Skip amortization" becomes "Skip depreciation" for equipment;
    - calques: "Leave the receivable in the ledger" becomes "Keep the receivable on the books";
    - parallel wording, so that a correct option does not stand out.
  - Lesson texts: Japanese word order, noun piles, dangling modifiers, articles and tense, and memos in the past tense. Account names are lowercase inside sentences.
  - Meaning errors: interest paid where it is received, "adding" where a gain and a loss are netted, a contribution margin that "accumulates" variable costs, and a sentence about costs other than sales and quality costs where the Japanese means sales and costs other than quality costs.
  - Terms:
    - 未収賃料 is Rent receivable;
    - 保有目的変更の振替益 is Gain on reclassification due to change in holding purpose;
    - 帳簿額 is Carrying amount;
    - 原価改善 is kaizen costing everywhere, as the glossary has it;
    - 請求書控え and 領収書控え are invoice and receipt copies, not stubs.
- `Worksheet`: a choice option must be one the page can send back and have graded, or the host does not start. The page sends the option's text as the browser shows it: trimmed, with runs of white space collapsed. So an option is now at most 128 characters, the grading limit (one constant for both), and is words between single spaces. The error names the rule.

## 0.1.0 working tree — English pages and lessons — 2026-11-25

- The language choice (`ja` or `en`) now covers the pages and the lessons as well as the messages. The settings card is "表示言語 / Language".
- `translations/en`: `glossary.json` (1,186 shared terms), `lessons.json` and `curriculum/*.json` (5,467 lesson texts) and `ui.json` (409 page texts), each from Japanese to English. The host loads the curriculum a second time with every Japanese string translated and stops at startup when a dictionary and the lessons are out of step.
- `/api/lessons`, `/api/coverage` and `/api/rates/exercises` answer in the request's language and are now `no-store`. Answers are graded against the options of the request's language. The allowance proposal's memo, the added retained earnings account, citations and the coverage edition follow the language.
- `Worksheet` keeps the questions of each language; `RateExercise` has `Text` titles and prompts; `PeriodClosing.AddRetainedAccount` takes the account's name; `Curriculum.Load` takes the translation.
- In the browser, `text.js` replaces `messages.js`: `t("…")` looks up a script's Japanese text, and the page's HTML is translated when the module loads. `/message-language.js` also exports `dictionary`. `<html lang>` follows the language, and messages no longer carry their own `lang`.
- The settings page's rounding example is one sentence with its two numbers as placeholders, so English word order works.
- In Japanese, the account column of the allowance proposal and of the closing tables is headed 勘定科目 instead of 科目 (科目 is the subject filter), and the break-even chart's last quantity label is right-aligned so that it stays inside the chart in both languages.
- A choice answer is accepted in either language, so grading does not depend on which language a request names.

## 0.1.0 working tree — message languages — 2026-11-25

- Messages are available in Japanese and English: the `message` of every error response, and the pages' progress, error, check-result and empty-state lines. Labels, headings and lessons stay in Japanese.
- `Accounting:MessageLanguages` lists the languages (`ja`, `en` by default; the first is the default). The `Message-Language` header takes precedence, then the `message-language` cookie; an unknown name is ignored.
- `/message-language.js` gives the page's language and the offered languages. Pages send the language with every API request, and the settings page applies a choice with a button.
- In the host, a message is a `Text` pair (`Messages`; the register messages and field names are in `Registers`), and every error response is an `ApiError`, which writes the message in the request's language. `DraftInputException` and the register input exception carry a `Text`, and their `Message` is the English text, for logs. The register messages about a field are built from its name, with the same Japanese text as before.
- The configuration lists of number cultures and languages are read by one helper (`ConfigurationList`, in its own file), and the two generated modules are written by one helper.
- In the browser, messages are pairs in `messages.js`, and `showMessage` writes one with its `lang`. The status texts in the HTML moved there, and the register page's progress text is 計算しています。 like the other pages.
- The allowance panel shows its own message when a request fails or returns no JSON, not the browser's error text. A wrong answer's expected value and the retry button stay marked as Japanese inside an English message.

## 0.1.0 working tree — number cultures — 2026-11-25

- `NumberCulture` reads the numbers a learner types as text in the learner's number culture:
  - journal amounts;
  - worksheet and rate answers;
  - rate amounts and percentages;
  - the allowance rate;
  - register amounts, quantities and general-ledger balances.
- How the culture is set:
  - The cultures come from `Accounting:NumberCultures`, as a list or one comma-separated value. The default list is `ja-JP`, `en-US`, `en-IN`, `de-DE`, `de-CH`, `fr-FR`, `sv-SE`.
  - The `Number-Culture` header takes precedence, then the `number-culture` cookie. A header naming a culture the host does not offer gets 409 `UNKNOWN_NUMBER_CULTURE`.
  - The symbols come from .NET's `CultureInfo`.
- What the reader replaces and how it reads:
  - It replaces the separate readers in the rate calculator, the register adapter and the worksheet grader, and the browser's journal normalization.
  - `RateDecimal` is renamed `DecimalText`, and the worksheet grader no longer parses `BigInteger`.
  - Grouped digits may not start with `0`, and only listed character forms are mapped or dropped, so superscript and circled digits, RLM, ALM and bidirectional overrides are rejected. White space around a number is ignored.
  - Integer answers may not have a decimal separator.
  - App data is read without digit groups.
- Register inputs accept `−`, full-width digits, `+`, surrounding spaces, `.5` and the culture's digit separators. The 30-digit limit before the decimal separator no longer counts leading zeros.
- `GET /api/culture` and the generated module `/number-culture.js` give the learner's culture and the supported cultures. In the browser:
  - Pages import the module and send their culture in the `Number-Culture` header.
  - Numbers are written with the host's symbols and group sizes; Intl is no longer used.
  - Default inputs are filled in the culture.
  - The settings page applies a choice with a button.
  - Journal amounts are sent as typed, and the journal and register inputs allow 32 and 64 characters for digit separators.
  - The register report and the rounding examples write negatives with the culture's sign.
- The rate response records its inputs as canonical decimal text. The register response and the period close record name the culture of their typed text (`numberCulture`).
- `/api/journal/totals` returns `incomplete`: the ids of entries with a line that has no account or no valid amount.
  - Such an entry is no longer partly totalled from its readable lines.
  - An unknown account in any line is rejected.
  - An empty amount also shows the indicator's `incomplete` state.

## 0.1.0 working tree — debit and credit columns from Core — 2026-11-25

- The SDK's `CalculateEntryTotalsAsync` returns `EntryTotalsResult` with the totals and Core's per-posting debit and credit columns, and checks that the columns follow the request's postings in order and that each line holds one canonical nonnegative column and a `0`.
- Period closing shows the closing entries and the next opening in Core's columns, one Core call for both. `PeriodClosing.SideOf`, which split a leading `-`, is removed. The lines are grouped by entry id once, and the call uses the ledger's own units. A zero posting's two `0` columns stay on the debit side, as before.

## 0.1.0 working tree — browser guard parses the scripts — 2026-11-25

- The worksheet check counts correct answers with `filter` instead of a counter, so the companion project's syntax-based arithmetic guard needs no extra allowed name.

## 0.1.0 working tree — review fixes for rejections, settings and large values — 2026-11-25

- The allowance adjustment passes Core's closing balances back to Core as expression literals. An opening without the contra-asset account again counts the existing allowance as 0 instead of returning 422.
- Rate totals and allowance amounts longer than 64 digits are calculated instead of returning 422, now that Core accepts expression literals up to its 1024-character amount limit.
- Core rejecting the app's own lesson data (formula answers, the break-even table, rate exercises and the example journal) responds with 503 `CORE_UNAVAILABLE` instead of 422. `coreCode` is Core's code only when it has the code shape, otherwise `UNKNOWN`.
- `PUT /api/settings/rounding` also requires a local `Host` (`localhost`, `127.0.0.1` or `[::1]`), so DNS rebinding cannot change the setting.
- The allowance rate range is read from the shape of the canonical decimal text instead of a digit-string comparison. `SingleFlight` forgets a failed or canceled task as soon as it ends.

## 0.1.0 working tree — configurable Core timeout — 2026-11-25

- `Accounting:CoreTimeoutSeconds` (environment `Accounting__CoreTimeoutSeconds`, default 30, 1 to 600) is passed to `AccountingCoreClient`. The companion project uses 2 seconds with a fake Core to test the timeout, crash, malformed-output and busy paths through the real web host.

## 0.1.0 working tree — rounding settings change only from this computer — 2026-11-25

- `PUT /api/settings/rounding` requires a loopback remote address; otherwise HTTP 403 `SETTINGS_LOCAL_ONLY`. `GET` is unchanged. Per-user settings or authentication remain out of scope for this prototype and are documented as required before publishing to several learners.

## 0.1.0 working tree — Core input rejections are 422 — 2026-11-25

- A `CoreInputException` with no specific mapping now responds with HTTP 422 `CORE_REJECTED` and Core's code in `coreCode` on every Web endpoint that calls Core (calculate, close, allowance, rates, answers, journal totals, break-even, registers). It was HTTP 503 `CORE_UNAVAILABLE`. Specific mappings and the 503 for transport failures, timeouts and malformed responses are unchanged.

## 0.1.0 working tree — review fixes for the worksheet views — 2026-11-25

- Add `LiabilitiesAndEquity` to `UnitWorksheet` and `Ticks` to `CostVolumeProfitResult`; the client rejects a result without five ticks. The balance sheet's 負債・純資産合計 row now shows Core's `liabilitiesAndEquity` instead of `assets.total`.
- Single-flight (a per-key `Lazy<Task>` removed on failure) for formula-question answers per lesson and for `GET /api/lessons/{id}/break-even`; successes are kept, failures are not.
- `PeriodClosing.SideOf` is the one place a signed Core amount becomes a debit or credit column; the closing columns and the next opening both use it.
- CVP chart: hidden with an error text until the table arrives, y axis and grid at Core's `ticks`, full-height quantity marker and an always-drawn, canvas-clipped break-even dot, no value comparisons. The journal indicator keeps its text while recalculating. `Math.` removed from catalog and journal scripts.

## 0.1.0 working tree — allowance, percentage totals and journal sums from Core — 2026-11-25

- Allowance existing, difference, increase and release, the percentage total (both bases), exercise grading and the journal-comparison group sums no longer use C# arithmetic; they use Core `calculateExpressions` and text comparison. `RateDecimal` now carries canonical text.
- `MatchesExample` is asynchronous and caches the example signatures. Responses are unchanged.

## 0.1.0 working tree — worksheet views, entry totals and CVP from Core — 2026-11-25

- Add typed records and `CalculateWorksheetAsync`, `CalculateEntryTotalsAsync` and `CalculateCostVolumeProfitAsync` for Core SPEC section 13. A null element in a result raises `InvalidDataException`.
- `POST /api/calculate` makes one `CalculateWorksheetAsync` call in place of the statements and trial-balance pair. Existing response fields are unchanged; `worksheet`, `accountLedgers` and `entryTotals` are added. `POST /api/close-period` returns the same worksheet and ledgers and adds `closingColumns`. The allowance path keeps its Core calls.
- Add `POST /api/journal/totals` and `GET /api/lessons/{lessonId}/break-even`.
- Remove the arithmetic from browser scripts: the worksheet columns, running ledger balances and trial-balance totals (books.js), the entry totals (journal.js, debounced 250 ms with stale requests cancelled), the CVP values, break-even and axis amounts (cvp.js), the liabilities-plus-equity total (statements.js, now `assets.total`), the closing debit and credit split (closing.js) and BigInt formatting (dom.js).
- Extend the SDK regression with exact request JSON, decoded responses, rejections and malformed responses for the three operations.

## 0.1.0 working tree — worksheet answers graded with Core values — 2026-11-25

- Add `ExpressionRequest`, `ExpressionLedger`, `ExpressionValue` and `CalculateExpressionsAsync` for Core's `calculateExpressions`. The request omits a null ledger and a null element in the result raises `InvalidDataException`.
- Remove the C# formula evaluator from the Web worksheet. Startup checks only token syntax; one Core call per lesson, over the lesson's example ledger, supplies every numeric answer, cached after success and run under the Core concurrency limiter. A non-integer value, a Core rejection or a transport failure reports `CORE_UNAVAILABLE`. The answers response is unchanged.
- Rewrite 205 formulas whose answer is a book value of the lesson's own example journal to name Core's trial-balance and statement values. The other formulas remain computations over the prompt's numbers.
- Extend the SDK regression with literal expression requests with and without a ledger, a decoded response, malformed responses and a Core rejection.

## 0.1.0 working tree — registers calculated by Core — 2026-11-25

- Add typed `calculateRegister` records and `CalculateRegisterAsync` to the SDK. Requests omit null properties because Core rejects properties that do not apply to an event kind.
- Replace the Web register state machines, rounding helper and control totals with one Core call. The adapter keeps request validation, sorting, default offset accounts, unit conversion and date attachment. The HTTP contract and response shape are unchanged. Core's register error codes map to HTTP 400 `INVALID_REGISTER` with Japanese messages. Delete `RegistersStock.cs` and `RegistersAssets.cs`.
- Extend the SDK regression with literal inventory and asset request JSON, a decoded response and malformed-response rejection.

## 0.1.0 working tree — SDK strictness and timeouts — 2026-11-25

- Reject repeated property names in Core responses as `InvalidDataException`, matching Core's request check.
- Raise `TimeoutException` when Core exceeds the request deadline and keep `OperationCanceledException` for caller cancellation. The Web host reports both as unavailable Core.
- Assert the literal request JSON for ledger, statement and draft operations in the SDK regression.

## 0.1.0 working tree — portable Grade 1 exercises — 2026-11-23

- Add the 1級 grade filter and original commercial accounting, industrial costing and management accounting exercises with source tables.
- Test Grade 1 rubric links and independent results in the companion project. Document how the application owns approval and period state.

## 0.1.0 working tree — close and subsidiary books — 2026-11-23

- Add two-stage closing and carry-forward in the Web app and typed closing operations in the .NET SDK.
- Generate and verify allowance increase and reversal proposals from the edited trial balance.
- Add four register views for receivables, payables, inventory and fixed assets, with dated inputs and general-ledger reconciliation.
- Add a Grade 3 closing adjustment case, nine Grade 2 commercial cases and eleven Grade 2 industrial cases with source data and independent test expectations.

## 0.1.0 working tree — rate application — 2026-11-23

- Expose the native exact rate calculation and checker through the C# SDK.
- Add shared Web rounding settings with 0 to 18 fractional digits, five modes, and line or total rounding. Persist each changed setting with its revision.
- Add the percentage calculator, downloadable calculation records and four graded practice cases.

## 0.1.0 working tree — expanded curriculum — 2026-11-22

- Expand the 2026 日商簿記 workbook to 161 exercises, 306 tracked topics and 393 answer checks across grade 3 and grade 2.
- Add topic search, syllabus navigation, journal comparison, trial balance and general ledger views, an eight-column workpaper and an interactive break-even chart.
- Add grade-specific expected results and executable syllabus coverage in the companion Playwright project.

## 0.1.0 working tree — 2026-11-22

- Add the Japanese bookkeeping Web worksheet with six exercises, editable multi-line entries, per-line cash activity and linked PL, BS and CS from Accounting Core.
- Add worked calculations and official question links. Exercise all six lessons and draft editing in the companion Playwright project.

## 0.1.0 working tree — 2026-11-21

- Add typed C# methods to calculate and check linked profit and loss, balance sheet and cash flow summaries per unit.
- Extend the SDK regression executable for nested statement responses and the C# example for a mixed cash payment, funding, an internal transfer, and statement checking.

## 0.1.0 working tree — 2026-11-20

- Copy only journal entries for the draft policy argument and derive the proposal from the captured input snapshot.
- Handle nonzero Core exit status after the subprocess exchange completes.
- Verify that a mutating policy leaves caller input intact and that a nonzero Core exit preserves its stderr diagnostic.

## 0.1.0 working tree — 2026-11-19

- Validate required fields and types in .NET Core responses before accepting a result or reporting an input rejection.
- Add standalone SDK protocol regression checks that exercise both client operations against a stub process.

## 0.1.0 working tree — 2026-11-14

- Created standalone local Git repository, CLI, .NET process SDK and independent C# example.
- Added source-input rejection/transport exception distinction, request cancellation, draft-policy proposal and before-image handling.
- Added documentation of the future app/policy boundary. No remote, package or release yet.
