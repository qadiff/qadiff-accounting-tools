# Scope and decisions

## 2026-11-28, one header for every page, and a shared layout system

- **The header is the same on every page.** Its links no longer depend on the page or the lesson. Before, the worksheet page mixed in-page anchors with page links and hid or showed two of them per lesson. The other pages each listed a different set, and the rates and settings pages had no link to the registers. The items moved whenever the page or the lesson changed, and the navigation wrapped unevenly on narrow screens. Now every page lists the same five links in the same order: 仕訳と財務3表, 補助簿・台帳, 割合計算, 計算設定 and C# SDK. The current page is marked, including on the worksheet page.
- **Every header link looks the same and has the same mark.** A green bar along the link's bottom edge marks the current page. A grey bar in the same place marks the link under the pointer. The bar always lies on a full-width line: the header's bottom line, or the first row's own line when the links take two rows. The statement tabs use the same bars. A first draft put the settings and the guide beside the brand, marked with a filled background, and the tools below as tabs. Two kinds of mark read as two kinds of link, so the draft was replaced.
- **Links to a lesson's sections belong to the lesson.** 仕訳帳, 財務3表, 決算と繰越, 確認問題 and 解説 are a row inside the lesson banner. The closing and question links still follow the lesson there. The SDK guide's contents use the same link style.
- **The links sit beside the brand where they fit, and otherwise move below it together.** Up to 33rem (528 px), and in English up to 60rem (960 px), they form two rows in three columns: the three tools, then the settings and the guide. Each link keeps its own width, so its bar is as wide as the link. English labels wrap on a phone. Sideways scrolling was rejected: it hid links and the current page's mark behind the edge and clipped the focus ring. For a given language and width, the header is the same on every page.
- **Layout system.** The header, the page title, the content and the footer share one width (80rem) and one left edge on every page. The tool pages are no longer narrower and centred. The scales are short:
  - spacing on a 4px step;
  - text at 12, 14, 16 and 20 px, the two titles and 13 px for dense tables;
  - corners at three radii (control, panel, card);
  - one height for fields and buttons, with a compact and a larger variant.

  Field borders have 3:1 contrast with the white field. Parts that do the same job share one rule:
  - an outlined panel is something to fill in: a journal entry, a register transaction, a question;
  - a filled tile is a figure or a note to read;
  - a tray with a raised option is a choice of one: the grade or the register;
  - an underline bar marks the current tab, in the header and in the statements.
  - A register transaction now looks like a journal entry, a numbered badge with a delete button at the top right. Its fields keep the same four-column positions in every transaction.
- No script, request or calculation changes. The only new text is the label of the lesson's section links, and it has an English entry.

## 2026-11-27, C# SDK guide on the Web

- Serve the SDK guide with Accounting Web and use its existing Japanese and English page text. The examples reference the SDK project and run Core as a local executable on the same host.
- Show both SDK paths with runnable examples. The trial-balance calculation uses Core directly, and the checker examples pass a result assembled from fixed amounts and a result with a missing row.
- Use `RegionInfo.ISOCurrencySymbol` in the guide to look up a currency code once at the application boundary. The unit definition supplies the ledger scale explicitly and gives posting and checking the same unit ID.

## 2026-11-26, the English revised for naturalness, and options checked at startup

- **How the English was revised.**
  - Language-model reviewers (Claude Sonnet) read all 7,062 dictionary entries in their lessons' context, in 11 parts.
  - They proposed changes only where a careful editor would mark the English: Japanese word order and calques, grammar, non-standard accounting terms, unclear or unfaithful sentences, and options that were unnatural or not parallel.
  - A checker held every proposal to the host's rules: the same numbers above ten and the same placeholders, no Japanese characters, options of at most 128 characters, and distinct options and account names.
  - A language model (Claude Opus) read all 662 proposals against the Japanese. It accepted, rewrote or rejected each one, and added 15 changes of its own.
  - Three more Sonnet reviewers read all 671 resulting changes against the Japanese, and their findings corrected 9 of them.
  - No professional translator or accounting expert has reviewed the English.
- **Terms kept as they were.** Some established terms are used consistently across many lessons. They stay, so that one term reads the same everywhere, even where another wording is common:
  - 予定 is "planned", as in planned allocation rate, rather than predetermined;
  - 圧縮記帳 is "reduction entry";
  - 引当金繰入 is "... provision expense";
  - 整備部門 is "servicing department", because 保守部門 is the maintenance department in the same lessons;
  - 保証債務見返 is "Contra account for guarantee obligations".
- **Options are checked at startup.** A learner answers a choice question by picking an option, and the page sends its text back as the browser shows it. The host therefore refuses at startup any option, in either language, that grading could not accept or match. This applies to all options, including wrong ones. A translator learns about an over-long or oddly spaced option when the host starts, not from a learner's error.

## 2026-11-26, Core now checks the order of register openings

- Core rejects an opening that follows an event of another kind (`OPENING_ORDER`), so SDK and CLI callers are protected too. The web register keeps its own check, which runs first: it names the row and explains the rule in the learner's language, and Core's code never reaches the page. No web code changes.

## 2026-11-25, the pages and lessons in English too

- The language choice now covers everything the learner reads: headings, buttons, table headings, help notes, the lessons and their account names, as well as the messages.
- Lessons are translated by dictionaries from each Japanese text to its English, beside the Japanese files, not by a second copy of the lesson files. So ids, amounts and formulas exist once, and the English curriculum cannot drift from the Japanese in anything but text. Shared terms live in one glossary, so an account name reads the same in every lesson. The host refuses to start when a dictionary and the lessons are out of step (a text without English, an unused entry), so a change to a Japanese lesson must update its English.
- The pages keep their Japanese text in the HTML and scripts and look it up in a dictionary sent with the language (`t()`), gettext-style, instead of the keyed `{ja, en}` pairs of `messages.js`. Every text has one source and needs no name. With the whole page in one language, single messages no longer carry `lang`. Only the options named in their own language do.
- A choice answer is accepted in either language, so a page whose language another tab has changed is still graded correctly. The options are distinct across both languages, and the explanation follows the request's language. Accounts that the host adds, such as retained earnings for closing, are decided on the Japanese lesson only.
- How the English was made: language-model translators (Claude Sonnet) worked from a style guide and the glossary. A checker and the host's startup checks required every text translated, no Japanese characters, the same numbers above ten and the same placeholders. Alignment was spot-checked, and the English pages were scanned in a browser for leftover Japanese. A language model (Claude Opus) then reviewed a sample of 364 entries as a bilingual accounting editor. Of the 320 random entries, 92% were fine, 6.6% had style issues and 1.3% had meaning errors. Its corrections were applied across the dictionaries, for example liability reserves as provisions, 減損 as shrinkage and 総記法 as the mixed-account method. No professional translator or accounting expert has reviewed it, so terminology and phrasing may still need correction.

## 2026-11-25, messages in Japanese and English

- The learner may read the messages in Japanese or English. The language is chosen separately from the number culture, as .NET separates `CurrentUICulture` from `CurrentCulture`, so a learner can read English messages and type `1.234,5`.
- Scope: the messages are the `message` of the host's error responses and the pages' progress, error, check-result and empty-state lines. Labels, headings, buttons, help notes, the lessons and their account names stay in Japanese. Translating the screens is a separate decision. (Extended the same day: see "the pages and lessons in English too".)
- Each message is a pair in code: `Text(Ja, En)` in C# (`Messages`, with the register messages in `Registers`) and `{ja, en}` in `messages.js`. So a message cannot exist in one language only, and no resource files, satellite assemblies or string keys are needed. The host writes a message in the request's language only in the error response (`ApiError`), so the code that rejects input does not pass the language around. A register message about a field starts with the field's name in both languages, so each name is written once (`NotPositive(Field.Quantity)`).
- The choice is kept per browser in a cookie, `ja` by default, and each page sends it back in `Message-Language`, as with the number culture. `Accept-Language` is not used: browsers send it with every request, so it would override the learner's choice or change the default from one computer to the next. An unknown language is ignored rather than refused, since a message in the default language reads nothing wrongly.
- The pages' fixed status texts moved from the HTML into `messages.js`. The register page now shows 計算しています。 like the other pages.

## 2026-11-25, numbers are read in the learner's culture

- Decimal separators, group separators and the way digits are grouped differ by language and region (`1.234,5` in German, `1 234,5` in French, `12,34,567` in India). The learner therefore chooses a number culture, and the C# host reads every number typed as text in it. Core still receives only canonical text. Messages and lessons stay in Japanese; translating them is a separate decision (messages: see "messages in Japanese and English" above).
- The symbols come from .NET's `CultureInfo` rather than a table of our own. A configured culture whose format the reader does not handle stops the host at startup instead of being read wrongly.
- Reading is string handling with no numeric type, so no digit is lost. Ambiguous text is rejected rather than guessed:
  - Digit groups must match the culture's sizes exactly and may not start with `0`, so `0.125` in German is an error, not 125.
  - A whole-yen journal amount or an integer answer may not contain a decimal separator, so `120,000` in German is an error, not 120.
- The reader maps a short list of characters (full-width forms, spaces, minus and apostrophe forms) and drops only marks that cannot reorder digits shown left to right (LRM, the zero-width space, the BOM), rather than applying NFKC. NFKC would read `¹` or `①` as digits, and dropping RLM would let `1<RLM>20<RLM>000` look like 100020 and be read as 120000.
- The choice is kept per browser in a cookie, `ja-JP` by default, and changes no shared state. Each page sends the culture it showed with every request that carries typed numbers (`Number-Culture`), so its numbers are never read in a culture that another tab chose later. A culture the host no longer offers is refused with 409 so that the page reloads. Pages import the culture as a module that the host generates, so it is known before their scripts run. A top-level `await` of a request would let `load` fire before the scripts attach their handlers.
- The browser writes numbers with the host's symbols and groups digits by the host's group sizes itself. It does not rely on Intl, which differs from .NET in its ICU data (`fr-CH` has a `.` decimal separator in .NET 10 on macOS and `,` in ICU 78), rejects some .NET culture names, and in older engines turns long digit strings into binary floating point. A number shown from the host's values reads back as the same number. Numbers inside the Japanese lesson material keep their notation.
- Typed numbers are read in one place (`NumberCulture.TryRead`), replacing three readers with different rules. The register page therefore accepts `−` and digit separators like the other pages. The register report and the rounding examples write negatives with the culture's sign (`-` in `ja-JP`) instead of `−`.
- The app's own data is read without digit groups. A record keeps the learner's text only together with the culture it was read in (registers, period close), or keeps canonical text (rates).
- Because only the host can read the amounts, the journal editor sends them as typed, and `/api/journal/totals` lists the entries it cannot total as `incomplete` instead of totalling their readable lines.

## 2026-11-25 Debit and credit columns from Core

- Show signed Core amounts in debit and credit columns only as Core returns them: the closing columns and the next opening come from `calculateEntryTotals` lines, computed by Core's proved `sides`. This replaces the presentation boundary that let the host split a leading `-` (`PeriodClosing.SideOf`). The host still only compares Core's column strings to choose the side to label. The SDK rejects a line that does not hold one canonical nonnegative column and a `0`. It cannot tell, without arithmetic, whether the filled column matches the posting's amount; that is Core's proved `sides`.

## 2026-11-25, who owns a Core rejection, and local-only settings

- A Core rejection of data the learner sent is the learner's to fix (422 `CORE_REJECTED`). A rejection of the app's own lesson data (formula answers, break-even tables, rate exercises, the example journal) is a defect in the app and is reported like an outage (503).
- The host passes Core's own results back to Core as literals instead of naming a ledger value that may be absent, such as `closing:` of an account with no balance row.
- Only a request from this computer that also names this computer in `Host` may change the shared rounding setting. Read-only endpoints stay open to any host.

## 2026-11-25, signed Core amounts as debit or credit columns

- (Replaced the same day by "Debit and credit columns from Core" above; `PeriodClosing.SideOf` is removed.) Presentation boundary: the host may show a canonical signed Core amount as a debit or credit column by its leading `-` (credit, with the rest as magnitude; otherwise debit). It is implemented once, in `PeriodClosing.SideOf`, and the closing columns and next opening both use it. Nothing else may split, add or compare amounts.
- Browser scripts format, compare strings, pick by index and convert Core values to canvas pixels. The liabilities-and-equity total and the chart's y-axis ticks come from Core. The companion project parses the scripts for number conversions, `Math`, code evaluation and arithmetic operators, and checks that the pages load only same-site scripts and carry no inline code. It judges by names, not types or data flow, so it is a guard, not a proof.

## 2026-11-25, allowance, percentage totals and journal sums belong to Core

- The user's rule that every accounting calculation happens in Core now covers these Web paths. The host may group, pick accounts, build expression tokens from text, pass Core values on and compare canonical text or a leading minus sign.
- Consequence: summing several total-basis source amounts uses Core literals of at most 64 characters.

## 2026-11-25, worksheet views, entry totals and CVP belong to Core

- Neither browser JavaScript nor the C# host computes an accounting value. Core's `calculateWorksheet`, `calculateEntryTotals` and `calculateCostVolumeProfit` supply the eight-column worksheet, account-ledger running balances, trial-balance totals, per-entry debit and credit totals and the break-even table. The browser may format amounts, compare strings, pick values by index and convert Core's values to canvas pixels.
- The balance sheet's "liabilities and equity" total shows `assets.total`. Core proves the two equal for every balance sheet it returns (guarantee G12), so the page does not add them again.
- The entry indicator checks only that each line has an account and a well-formed amount, which is validation. Totals and the balanced verdict come from Core after a 250 ms debounce; a newer edit cancels the older request.
- Break-even values are rounded half away from zero at scale 4 and are converted to numbers only to place the chart's dot.
- The existing response fields and the companion project's tests are unchanged, except that its report-sorting helper ignores the added response fields. A script check in the companion project fails on `BigInt`, `parseInt(` or `parseFloat(` anywhere and on `Number(` outside `cvp.js`.

## 2026-11-25, worksheet answers are computed by Core

- Numeric worksheet answers are computed by Core's `calculateExpressions`, not in C#. The Web host validates only the syntax of formula tokens and compares the learner's integer with Core's canonical value.
- A formula whose answer is a book value of the lesson's example journal names the Core value instead of repeating the number: revenue and expense accounts use their period movement (`credit:` minus `debit:`), other accounts their `closing:` balance, and totals such as `netIncome`. Formulas that compute from numbers in the prompt stay as postfix expressions, which Core also evaluates.
- A broken formula, an unknown value name or a non-integer result is not found at startup; it surfaces on the first graded answer of that lesson as `CORE_UNAVAILABLE`, and failures are never cached.

## 2026-11-25, register arithmetic belongs to Core

- Every register calculation (balances, cost layers, depreciation, disposals, control totals and reconciliation) runs in Core's `calculateRegister`. C# may parse and validate request shape, convert decimal text to integer minor-unit strings, map accounts, sort, and attach dates. It does not add, subtract, multiply, divide, round or compare amounts. Validation of amount signs, stock sufficiency, settlement limits and period ranges is Core's, reported as `CODE:eventId`.
- Offset accounts that collide with the gain or loss account of an asset register are now rejected by Core (`OFFSET_ACCOUNT`); they were accepted before.
- C# shape validation (identifiers, number format, allowed fields, ordering of opening rows) now runs over all events before Core applies its rules, so a shape error in a later event is reported before an earlier rule error.
- The reconciliation fields the page reads keep their names: Core's `ledger` and `ledgerDifference` are exposed as `draftGl` and `draftDifference`.

## 2026-11-25, SDK response strictness and timeout contract

- Treat a response with repeated property names as malformed rather than accepting the last value, as Core does for requests.
- Report an expired deadline as `TimeoutException` and a cancelled caller token as `OperationCanceledException`. Both terminate the Core process tree, so a caller can retry or give up on the right condition.
- Pin the request wire format with literal JSON in the SDK regression, so renaming a property or enum value is a visible contract change.

## 2026-11-23, portable Grade 1 exercises and application workflow

- Add the portable parts of the 2026 Grade 1 syllabus as original exercises with source records and independent expectations. Contract terms, rates and accounting choices are provided by the exercise. National rules and mandated presentation are represented in the scope notes. [Grade 1 scope](grade-one-scope.ja.md)
- Keep period selection, approval, final posting, locking and reopening with the application that owns the ledger. The app retains the snapshot it approved and uses the calculation and checker on that snapshot. Tools presents the arithmetic and the next opening in a worksheet.

## 2026-11-23, period close, registers and source exercises

- Calculate final PL, BS and CS from the adjusted journal. Close income and expense balances into an income summary and then into the selected equity account using the Lean closing operation. Open the next period from the resulting permanent balances. Keep browser-tab records and export JSON with the original inputs and both stages.
- Use typed dated source rows for customer, supplier, item and asset detail. Derive exact proposed postings, validate the whole draft through Core, and compare its control balances with the independently maintained detail and optionally supplied general-ledger figures.
- Apply a supplied allowance estimate to the live receivable balance using Core at the posting scale. A positive or negative difference produces a checked increase or release proposal that the user adds to the adjusting journal.
- Add original exercises that show source data and support entry from an empty journal. Supply exchange, recognition, time, tax and cost inputs as exercise assumptions. The chart of accounts and measurement assumptions live in Tools.

## 2026-11-23, rate application and rounding settings

- Route percentage rounding through the SDK to Core's exact rate operations, with the source and output scales exposed in the trace.
- Store one versioned Web-host rounding setting, defaulting to nearest with ties away from zero, four retained fractional digits and rounding after adding the source amounts. Treat the setting as a snapshot during a request.
- Apply the same Web setting to the rate calculator and the four percentage exercises. Compare answers without rounding the submitted amount. Download the original inputs, exact fractions, applied settings and results as a calculation record.

## 2026-11-22, expanded curriculum

- Use the 2026 日商簿記 syllabus and original exercises. Keep the grade, page and official section link on each topic. Maintain the required syllabus positions and independent expected results in the companion test repository.
- Present Core's trial balance, general ledger and linked statements for each draft. Apply the syllabus-specific measurement assumptions through the exercise data and exact answer formulas in the Web app.
- Compare journal entries with the worked example separately from Core's arithmetic validation. Exercise equivalence uses posting groups within a journal entry and preserves the statement cash classifications.
- Keep the workbook and CVP views within their lesson inputs. Two dedicated views show how adjusted balances and sales quantities affect the calculations.

## 2026-11-22

- Offer a Japanese learning worksheet in `apps/AccountingWeb` with .NET 10, static browser assets and the existing SDK. A single-period draft is kept in browser memory with fixed lesson opening balances and classifications. The draft workflow needs no database or posting state.
- Start with six original exercises based on Japanese Chamber of Commerce and Industry sample question topics. Maintain source attribution and worked calculations with the lesson assets. Use a net cash activity summary to show how the input journals affect all three reports.
- Keep the real-browser tests in an independent `qadiff-accounting-tools-test` repository. Its runner starts the Web host using an explicit local Core binary.

## 2026-11-21

- Expose Core's additive linked statement operations through the existing versioned subprocess interface. Reuse the ledger input and verdict contracts and add typed reporting and result records.
- Require caller-supplied account kinds and cash posting allocations. Use Core's direct cash flow projection and validation without adding classification or jurisdiction policy to the SDK.

## 2026-11-20

- Derive both the draft entries and the proposed input's units and opening balances from the retained snapshot. Copy the policy's returned entries before submitting the complete proposal to Core.
- Classify a nonzero Core exit as a transport failure before interpreting stdout as a protocol response.

## 2026-11-19

- Require the version 1 response envelope and operation-specific payload in the .NET SDK. A well-formed Core rejection raises `CoreInputException`, malformed responses raise `InvalidDataException`, and a candidate mismatch returns a verdict.

## 2026-11-14

- User chose both CLI/SDK tooling and future accounting applications in this repository, starting with CLI/SDK.
- Consume Core through its explicit versioned JSON process interface. A sibling filesystem path is development-only and must not silently become a release dependency.
- Implement calculate/check client modes and a typed draft-policy seam. Always revalidate the whole proposal and retain its before-image.
- Use .NET 10 and standard-library JSON/process/BigInteger APIs. No external NuGet packages or hosted calculation service.
- No application database, authentication, posting UI, tax rules or production ledger is created in this initial work.
