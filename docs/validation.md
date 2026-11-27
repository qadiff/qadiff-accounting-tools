# Executed validation

## 2026-11-28, the header as one list of five links

- The companion project's typecheck, 28 unit tests and all 476 Playwright tests in every project passed on the final working tree. `verify:all` was not run, since Core, the C# code and the lessons did not change.
- Chromium measured the header of the five pages in Japanese and English at 16 widths from 320 to 1440 px, including both sides of the 528 and 960 px breakpoints.
  - At every width the links had the same positions, and the header the same height, on every page.
  - No page overflowed sideways.
  - The link texts lined up with the brand and the content's left edge. On the brand's row the last text lined up with the content's right edge.
  - The current page's bar lay on the header's bottom line, or on the first row's line when the links took two rows.
- A review by a language model (Claude Sonnet) found that on two rows the bar of a first-row page floated between the rows, and that these notes overclaimed. The first row's line and the wording were added. A second review of that change found nothing significant.

## 2026-11-27, one header and a shared layout

- The companion project's typecheck, 28 unit tests and all 476 Playwright tests in every project passed on the final working tree. This includes the UI text dictionary check and the 320 px and 390 px overflow assertions. `verify:all` was not run, since Core, the C# code and the lessons did not change.
- Chromium screenshots of the five pages were compared before and after:
  - in Japanese at 320, 390, 768, 1280 and 1440 px;
  - the headers in English at 390, 900, 1100 and 1440 px;
  - the register example and the closing, allowance, break-even, eight-column workpaper, source-table and coverage panels at 390 and 1440 px.
  - None of the checked pages overflowed sideways.
  - The header showed the same items in the same places on every page.
  - From 320 px the Japanese tabs fit on one line. The English tabs wrapped their labels and kept the current tab in view.
- A review by a language model (Claude Sonnet) of the diff found that the scrolling tabs clipped the focus ring and could hide the current English tab. It also found a lost minimum height for the amounts text area, closing tables that could scroll with long amounts, field borders below 3:1 contrast, a narrow journal at 1280 px, and overstated wording in these notes. All of these were changed before the final test run.

## 2026-11-27, C# SDK guide on the Web

- The Web app built without warnings. The guide's shell commands built Core and ran the C# demo with `--statements`.
- The C# blocks copied from the guide ran in a new .NET 10 console project referencing the SDK. They returned the expected trial balance and linked statements, accepted the complete candidate, reported `ROW_CARDINALITY:sales:JPY` for the missing row, and produced the expected rounding and closing results.
- The companion project's typecheck, 28 unit tests, and all 29 tests in `english-pages.spec.ts` passed. Chromium also opened the Japanese guide from the app's navigation and verified the English guide's layout at a width of 390 pixels.
- The guide's `RegionInfo("JP")` example ran in a fresh .NET 10 console project and returned the expected JPY results. The 28 unit tests passed again, and Chromium checked the revised Japanese and English examples on the running Web app.

## 2026-11-26, natural English and options checked at startup

- `npm run verify:all` in the companion project passed with Core 26e3115, Tools b6a980a and the companion project c2ecd15 in 316 s. These commits hold exactly the verified working trees. The run covered:
  - the Core build, Lean guards, the standard-axiom audit for 101 theorems and `leanchecker --fresh` for both roots;
  - every Core suite and the schema check;
  - the Tools builds with zero warnings, ProtocolRegression and the C# demo;
  - the typecheck, 28 unit tests and 475 Playwright tests in all projects.
- `translations/en` changed in 671 entries. "Scope and decisions" says how they were reviewed.
  - The companion project's fixed English answers changed for the 10 correct options that were reworded.
  - The English grading test passed for all 136 choice questions.
  - A checker confirmed the rules for every changed text: the same numbers and placeholders, no Japanese characters, the length limits, and distinct options and account names.
- Manual checks of the new startup rule. Each used a copy of the built host with one English option changed in `glossary.json`:
  - The host refused to start and named the question for each of these options:
    - an option of 129 characters, both a wrong one (`g1t-receivables-with-recourse`/`secured-borrowing`) and a correct one (`g3-checks-and-bank-accounts`/`received-check`);
    - a space at either end;
    - two spaces inside;
    - a tab inside.
  - It started with an option of exactly 128 characters, and with the unchanged option.

## 2026-11-26, Fixed English answers for every choice question

- `npm run verify:all` in the companion project passed with Core 26e3115, Tools cf6da0b and the companion project c72e660 in 303 s. These commits hold exactly the verified working trees. The run covered:
  - the Core build, Lean guards, the standard-axiom audit for 101 theorems and `leanchecker --fresh` for both roots;
  - every Core suite and the schema check;
  - the Tools builds with zero warnings, ProtocolRegression and the C# demo;
  - the typecheck, 28 unit tests and 475 Playwright tests in all projects.
- No Tools code or data changed. The companion project now fixes the English of the correct option of all 136 choice questions, in place of the 12 fixed answers. Two language models, Claude Opus and Claude Sonnet, each read all 136 against the Japanese answer, prompt and options. Neither found a wrong translation of a correct option.
- The new test failed for each of these changes to `translations/en/glossary.json`, and named the question. The file was restored after each run.
  - Swapping the English of the correct and a wrong option of `g3-eight-column-worksheet`/`profit-placement`, a question that the 12 earlier answers did not cover.
  - Swapping the shared account names 支払利息 and 受取利息, which failed `g2c-intercompany-loans-and-interest`/`eliminate-credit`.
  - Rewording the correct option 雑益, which failed `g3-cash-count`/`surplus`.

## 2026-11-26, Core's bounded JSON numbers and fixed English answers

- `npm run verify:all` in the companion project passed with Core b742d06, Tools 71c80cf and the companion project e2c1854 in 309 s. These commits hold exactly the verified working trees. `LAKE` named a wrapper with another file name, and no `lake` was on PATH. The run covered:
  - the Core build, Lean guards, the standard-axiom audit for 101 theorems and `leanchecker --fresh` for both roots;
  - every Core suite and the schema check;
  - the Tools builds with zero warnings, ProtocolRegression and the C# demo;
  - the typecheck, 28 unit tests and 475 Playwright tests in all projects.
- No Tools code changed. The Web host and the C# adapters build Core's requests with small numbers, so none reaches Core's new number bound.
- The English grading tests compare with 12 fixed answers. The dictionary was restored after each of these runs:
  - swapping the English of the correct and a wrong option of `g3-basic-equation`/`elements` failed 3 tests;
  - swapping a pinned grade-1 management pair, and a grade-1 transactions pair, failed the new test.

## 2026-11-26, Core's amount limit and register openings

- `npm run verify:all` in the companion project passed with Core 44b6f95, Tools 11d3164 and the companion project 7234082 in 302 s. These commits hold exactly the verified working trees. The run covered:
  - the Core build, Lean guards, the standard-axiom audit for 101 theorems and `leanchecker --fresh` for both roots;
  - every Core suite and the schema check;
  - the Tools builds with zero warnings, ProtocolRegression and the C# demo;
  - the typecheck, 28 unit tests and 474 Playwright tests in all projects.
- No Tools code changed. The web register's own opening-order check runs before Core, so the browser tests of the registers pass unchanged.
- The companion project's `verify:all` now stops before building when lake or `jsonschema` is missing, and runs Playwright with `--forbid-only`. This run used a Python with `jsonschema`.

## 2026-11-25, English pages and lessons

- `npm run verify:all` in the companion project passed with Core 9eb9449, Tools 582b0d3 and the companion project f90c9af in about 5 minutes. These commits hold exactly the verified working trees. The run covered:
  - the Core build, Lean guards, the standard-axiom audit for 101 theorems and `leanchecker --fresh` for both roots;
  - every Core suite and the schema check (14 examples, 139 boundary cases);
  - the Tools builds with zero warnings, ProtocolRegression and the C# demo;
  - the typecheck, 23 unit tests and 474 Playwright tests in all projects. The Japanese tests that existed before passed unchanged.
- New tests:
  - `english-pages.spec.ts` (27 tests):
    - It scans English pages for Japanese left outside elements named in their own language: five lessons, the allowance, settings, rates, the four registers, the worksheet and the period close. It also asserts that there are no page errors, with a Japanese control.
    - It compares the English lesson, coverage and exercise responses with the Japanese ones in structure.
    - It checks grading, the allowance memo, the retained earnings account and the rates page in English.
  - `ui-text.test.mjs` checks that every `t()` text and every Japanese text in the HTML has exactly one English entry, with the same placeholders.
  - `message-languages.spec.ts` follows the new module and `<html lang>`.
- Each targeted behaviour, when broken, failed tests of the two language specs, and the Tools tree was restored after each run:
  - the lesson catalog always Japanese: 12 tests failed;
  - the coverage always Japanese: 9 tests failed;
  - choice answers graded only in Japanese: 4 tests failed;
  - the allowance memo always Japanese: 1 test failed;
  - the added retained earnings account keeping its Japanese name in English: 8 tests failed;
  - templates not translated: 8 tests failed;
  - attributes not translated: 15 tests failed;
  - placeholders not filled: 4 tests failed.
- Manual checks:
  - A copy of the built host refused to start in each of these cases, and the restored copy started:
    - a lesson text without English, together with an unused entry;
    - Japanese left in an English text;
    - a glossary term translated again in a file dictionary;
    - a repeated key;
    - a null value.
  - The English `/api/lessons` (947 KB), `/api/coverage` and `/api/rates/exercises` contained no Japanese characters.
  - A browser scan of the English pages found no Japanese text outside the language pickers. The same scan of the Japanese pages found about 1,570 Japanese texts per lesson page.
- How the English was checked:
  - A checker made sure that every text was translated with no Japanese characters, the same numbers above ten and the same placeholders. Option and account names had to stay distinct within a lesson.
  - A language model (Claude Opus) reviewed 364 sampled entries. Of the 320 random ones, 92% were fine and 4 had meaning errors.
  - 872 strings were corrected after that review, including the reported errors and systematic terms.
  - No professional translator or accounting expert has reviewed the English.
- Not covered by automated tests:
  - A failure to load `/message-language.js` or `/text.js`. The page scripts then do not run.
  - The moment before `text.js` has translated a page's static HTML, when its Japanese is visible. Module preloads shorten it.
  - English wording that a mechanical check cannot judge, such as "1 lessons" for a count of one and "12 %" with a space before a percent unit.
  - The repository's `guide.md` and the external source documents, which stay in Japanese.

## 2026-11-25, message languages

- `npm run verify:all` in the companion project passed with Core 9eb9449, Tools fe157ff and the companion project fb5d180 in about 5 minutes. These commits hold exactly the verified working trees. The run covered:
  - the Core build, Lean guards, the standard-axiom audit for 101 theorems and `leanchecker --fresh` for both roots;
  - every Core suite and the schema check (14 examples, 139 boundary cases);
  - the Tools builds with zero warnings, ProtocolRegression and the C# demo;
  - the typecheck, 20 unit tests and 446 Playwright tests in all projects. The 422 tests that existed before this change passed with Japanese messages unchanged.
- New tests:
  - `message-languages.spec.ts` (23 tests) covers:
    - the module and the header-cookie-default precedence (case-insensitive, unknown names ignored);
    - 26 error requests in both languages, with the same status, code and ids and no Japanese characters in the English message;
    - exact English for representative messages;
    - English pages with `lang="en"`, and a page that keeps its language after another tab changes the cookie;
    - the completeness of `messages.js` and the settings picker.
  - `core-failures.spec.ts` checks `CORE_REJECTED` (with its `coreCode`) and `CORE_UNAVAILABLE` in English.
- Each targeted behaviour, when broken, failed tests of `message-languages.spec.ts`, and the Tools tree was restored after each run:
  - preferring the cookie over the header: 3 tests failed;
  - an unknown header not falling back to the cookie: 1 test failed;
  - error responses always in Japanese: 10 tests failed;
  - the Japanese field name in an English register message: 3 tests failed;
  - JSON requests without the language header: 3 tests failed;
  - messages shown without `lang`: 4 tests failed;
  - one English message left in Japanese: 1 test failed.
- Manual checks: `Accounting__MessageLanguages` set to `fr`, to `ja,,en`, to `ja, JA` or to an empty value stopped the host at startup with an `InvalidOperationException`. `en, ja` made English the default and still honoured a `ja` header, and `en` alone ignored a `ja` header.
- Not covered by automated tests:
  - a failure to load `/message-language.js`, after which the page scripts do not run;
  - the startup checks above;
  - how a screen reader voices the marked messages (only the `lang` attribute is tested).

## 2026-11-25, number cultures and negative inputs

- `npm run verify:all` in the companion project passed with Core 9eb9449, Tools e258e8b and the companion project aac8bda in about 5 minutes. These commits hold exactly the verified working trees. The run covered:
  - the Core build, Lean guards, the standard-axiom audit for 101 theorems and `leanchecker --fresh` for both roots;
  - every Core suite and the schema check (14 examples, 139 boundary cases);
  - the Tools builds with zero warnings, ProtocolRegression and the C# demo;
  - the typecheck, 20 unit tests and 422 Playwright tests in all projects.
- New tests:
  - `negative-inputs.spec.ts` (7 tests) covers the rejection of negative journal amounts, register values and allowance rates, with their codes and Japanese messages.
  - `number-cultures.spec.ts` covers the culture endpoint and module, 37 reading cases, a display-to-reading round trip in each of the 7 supported cultures, header precedence and the 409 for an unknown culture, and de-DE journals, registers, answers, allowance rates and pages.
- Each targeted test failed when its behaviour was broken, and the Tools tree was restored after each run:
  - reading zero-led digit groups: 2 tests failed;
  - preferring the cookie over the header: 3 tests failed;
  - accepting a fraction in an integer answer: the `14100.0` test failed;
  - the journal page not sending its culture: 1 test failed;
  - pre-filling the allowance rate canonically: 1 test failed;
  - accepting a `-` in a journal amount: 1 test failed.
- Manual checks:
  - `Accounting__NumberCultures` set to `xx-YY`, to an empty value or to `de-DE,,ja-JP` stopped the host at startup with an `InvalidOperationException`. `de-DE, ja-JP` started with `de-DE` as the default.
  - Pages rendered in `ja-JP`, `de-DE` and `sv-SE` in Playwright's Chromium with no script errors.
  - On this machine, .NET 10 (system ICU) and Node 24 (ICU 78) disagree on `fr-CH`'s decimal separator. This is why the browser writes the host's symbols.
- Not covered by automated tests:
  - a failure to load `/number-culture.js`, after which the page scripts do not run;
  - a page restored from the back/forward cache, which Playwright's Chromium does not use (the header keeps such a page's requests in its own culture);
  - `/api/journal/totals` failing with 503, where an unreadable entry shows that its totals could not be calculated rather than that it is incomplete.

## 2026-11-25, Core posting columns, lesson-data rejections and the browser guard

- `npm run verify:all` in the companion project passed with Core a2ff076, Tools 8d15552 and the companion project b0ce9e8 in about 5 minutes. The run covered the Core build, Lean guards, the standard-axiom audit for 101 theorems, `leanchecker --fresh` for both roots, every Core suite and the schema check. It built the Tools projects with zero warnings, passed ProtocolRegression and ran the C# demo against Core. It also passed the typecheck, 20 unit tests and the full Playwright suite: 338 tests, all projects.
- ProtocolRegression rejects entry-total lines that are missing, extra or out of order, or that name another entry, account or unit. It also rejects lines whose columns are not one canonical nonnegative integer and a `0`. It accepts a zero posting's two `0` columns.
- New tests in `chromium-core-failures`:
  - Core rejecting a lesson's break-even table or formula answers gives 503 `CORE_UNAVAILABLE`. The response has no `coreCode` and none of Core's code or message. The host logs `Accounting Core rejected lesson data: <code>:simulated rejection`, and the same request gives 200 once the rejection stops, so the failure is not cached.
  - An input rejection without a code gives 422 `CORE_REJECTED` with `coreCode` `UNKNOWN`, and a coded one gives only its code. Neither response contains Core's detail.
- Each of these tests failed when the C# behaviour it targets was removed:
  - `OnLessonData` around the break-even and expression calls (422 instead of 503);
  - the `UNKNOWN` fallback and the code-only `coreCode`;
  - the failure eviction in `SingleFlight` (503 instead of 200 after the rejection stopped);
  - the lesson-data log line.
  These mutation runs used the tests as first committed (companion 6f05ab8); later commits only added assertions.
- The browser guard's self-tests cover each rule in [SPEC.md](SPEC.md), and the real `wwwroot` passes.
- Not covered by automated tests: `SingleFlight` removing a failure that no caller awaited.

## 2026-11-25, review fixes for rejections, settings and large values

- `npm run verify:all` in the companion project passed with the Core change that accepts 1024-character expression literals. It built the C# demo and Web app with zero warnings, passed ProtocolRegression, and ran the C# demo against Core. It also passed the typecheck, 17 unit tests and the full Playwright suite: 334 tests, all projects.
- New API tests:
  - allowance with an opening that lacks the allowance account: existing `0`, increase `2000`;
  - allowance with an 80-digit receivable: 400 `ALLOWANCE_LIMIT` for the proposed line, not 422;
  - two 100-digit rate amounts at 50 % on total and line basis;
  - a loopback `PUT /api/settings/rounding` with a foreign `Host`: 403.
- Run against the previous code, the allowance and Host tests failed as expected: 422 instead of 200, and 200 instead of 403.
- Manual check of the loopback restriction, run before the Host check was added:
  - the app was published, bound to `0.0.0.0` and called through this computer's LAN address;
  - `PUT` returned 403 `SETTINGS_LOCAL_ONLY` and `GET` returned 200;
  - the same `PUT` through 127.0.0.1 returned 200.
- Not covered by automated tests:
  - the 503 response and log line for rejected lesson data, and the `UNKNOWN` fallback of `coreCode`, because the shipped lessons and the real Core cannot trigger them;
  - `SingleFlight` removing a failure that no caller awaited.

## 2026-11-25, Core rejections, local-only settings and failure paths

- Built the Web app with zero warnings; ran ProtocolRegression (passed).
- In the companion project: `npm run typecheck` and `npm run test:unit` (7 tests) passed; the full Playwright suite (331 tests, all projects) passed with the local Core binary. The new tests are one API test (an opening of 1024 nines balanced by eleven credits plus a journal adding 1 gives 422 `CORE_REJECTED` with `coreCode` `LIMIT_RESULT`) and five in `chromium-core-failures`, which runs a second web host against a fake Core with a 2 s timeout: timeout, crash and non-JSON output each give 503 `CORE_UNAVAILABLE`; 30 concurrent slow calls give only 503 `CORE_UNAVAILABLE` or `CORE_BUSY`, at least one `CORE_BUSY` and no 500; the page shows its error and recovers on the next calculation.
- The loopback restriction on `PUT /api/settings/rounding` was exercised only from 127.0.0.1 (the existing rounding tests); a non-loopback request was not tested.

## 2026-11-25, review fixes for the worksheet views

- Built the C# demo and Web app with zero warnings; ran ProtocolRegression (now covering `ticks` and `liabilitiesAndEquity`) against the stub.
- In the companion project: `npm run typecheck` and `npm run test:unit` (7 tests) passed; the full Playwright suite (325 tests) passed twice in a row with the local Core binary, with no flaky test. The curriculum comparison now also checks `worksheet`, `accountLedgers` and `entryTotals` against the independent TypeScript reference.

## 2026-11-25, allowance, percentage totals and journal sums from Core

- Built the C# demo and Web app with zero warnings; ran ProtocolRegression and the demo `--statements` check against the local Core binary.
- Ran the Playwright suite (325 tests, unchanged) with the local Core binary; all passed, including the allowance, rounding and journal-comparison tests.

## 2026-11-25, worksheet views, entry totals and CVP from Core

Local checks used macOS arm64 and .NET SDK 10, with the Core binary that implements `calculateWorksheet`, `calculateEntryTotals` and `calculateCostVolumeProfit`.

- `dotnet build` of `examples/CSharpDemo` and `apps/AccountingWeb` finished with zero warnings and errors.
- `dotnet run --project tests/ProtocolRegression` passed, including exact request JSON, decoded responses, rejections and malformed responses (null elements, missing and mistyped properties, a repeated property) for the three operations.
- `dotnet run --no-build --project examples/CSharpDemo -- <native Core> --statements` passed.
- The companion project's full Playwright suite (321 existing tests plus 4 new API tests for `/api/journal/totals` and `/api/lessons/g2i-cvp-chart/break-even`) passed twice in a row against the Web host and Core. Earlier full runs during development each had one timing-related failure that passed when rerun alone; its cause was not investigated. Its report-sorting helper now ignores the response fields added by this change; no spec was edited.
- The companion project's `npm run test:unit` passed, including the script check that rejects `BigInt`, `parseInt(` and `parseFloat(` in `apps/AccountingWeb/wwwroot/*.js` and `Number(` outside `cvp.js`.
- The journal editor first asked Core for each entry's totals separately, so opening a lesson with many entries sent a burst of Core requests. Together with four browser workers this could exhaust the host's Core queue, and three full runs each had one intermittent failure. The editor now sends one debounced request for the whole journal. Two consecutive full runs then passed all 325 Playwright tests, and the unit tests including the browser-arithmetic guard passed.

## 2026-11-25, worksheet answers graded with Core values

Local checks used macOS arm64 and .NET SDK 10, with the Core binary that implements `calculateExpressions`.

- `dotnet build` of `examples/CSharpDemo` and `apps/AccountingWeb` finished with zero warnings and errors.
- `dotnet run --project tests/ProtocolRegression` passed, including the expression request JSON with and without a ledger, a decoded response, malformed responses and a Core rejection.
- `dotnet run --no-build --project examples/CSharpDemo -- <native Core> --statements` passed.
- The full companion suite (321 Playwright tests, answering all 933 questions through the browser) passed against the Web host and the Core binary, unchanged.

## 2026-11-25, registers calculated by Core

Local checks used macOS arm64 and .NET SDK 10, with a frozen Core binary that implements `calculateRegister`.

- `dotnet build` of `examples/CSharpDemo` and `apps/AccountingWeb` finished with zero warnings and errors.
- `dotnet run --project tests/ProtocolRegression` passed, including literal inventory and asset register request JSON, a decoded inventory and asset response, and malformed register responses (null movement, null allocation, null reconciliation row, null ledger row, missing entries) rejected as `InvalidDataException`.
- `dotnet run --no-build --project examples/CSharpDemo -- <native Core> --statements` passed.
- `specs/registers.spec.ts` in the companion project passed (7 tests) against the Web host and the frozen Core, unchanged.
- The full companion suite (321 Playwright tests) passed against the Web host and the frozen Core, unchanged.
- After the review fixes (duplicate unmapped properties, kill race, pid-file polling, field-specific register messages): both builds with zero warnings, `tests/ProtocolRegression` three times, the C# demo `--statements`, and the full companion suite (321 Playwright tests) all passed against the current Core binary.

## 2026-11-25, SDK strictness, timeouts and request wire formats

Local checks used macOS arm64 and .NET SDK 10.

- `dotnet build` of `examples/CSharpDemo` and `apps/AccountingWeb` finished with zero warnings and errors.
- `dotnet run --project tests/ProtocolRegression` passed. New cases cover a repeated top-level and a repeated nested property in a response (both `InvalidDataException`; the first case failed when the option was temporarily reverted), a deadline expiry (`TimeoutException`) and caller cancellation (`OperationCanceledException`, not `TimeoutException`), with the stub Core process confirmed gone after each, and literal request JSON for calculate, check, statements, statement checks and draft calculation.
- `dotnet run --no-build --project examples/CSharpDemo -- <native Core> --statements` passed against the real Core binary.
- The Web host and the TypeScript browser tests were not run for this change.

## 2026-11-23, portable Grade 1 exercises

- The TypeScript typecheck and all 319 Playwright tests passed against the ASP.NET Core host and native Lean Core. The catalog and independent fixture checks cover 271 exercises, 933 answers and 343 syllabus positions. The 89 Grade 1 exercises cover 118 selected positions and 361 graded answers.
- Grade 1 browser cases read source material, enter representative journals from a blank worksheet and check the actual Core reports. The cases include installment and construction transactions, consolidated adjustments, cash flow reconciliation, process costing and ABC.
- A published Release build ran from outside the source tree. It returned the Grade 1 catalog with all source tables, computed the ABC example's statements, and graded the IRR comparison and its present-value check.

## 2026-11-23, period close, allowance and subsidiary books

- The .NET Web build and the SDK protocol regression passed. The CLI forwarded a closing request with a profit in JPY and a loss in USD and returned both retained balances in their original units.
- The TypeScript typecheck and all 223 Playwright tests passed with the live ASP.NET Core app and native Lean Core. Browser checks cover the new source-based commercial and industrial exercises, edited allowance increases and reversals, two sequential closes, carry to the next period, saved records and four subsidiary registers. API tests cover losses, zero transfers, invalid opening accounts and unbalanced drafts.
- A published Release build ran from outside the source tree. It applied a 2,500 yen allowance reversal, closed the ledger, opened the next period with the 2,000 yen allowance, reflected zero initial profit in the new period and reconciled a USD receivable register to a supplied general-ledger amount.

## 2026-11-23, rate rounding and settings

Local checks used macOS arm64, .NET SDK 10.0.402, Lean 4.35.0 and Chromium via Playwright 1.65.1.

- Built the Web app with zero warnings and errors. The SDK regression passed, and a separate C# smoke test called the native Core calculator and checked both an exact result and a candidate with a changed amount. The CLI forwarded the working calculation example to the same executable.
- Started a local published Release artifact from outside the source directory with an isolated settings file. After saving a two-digit, per-line rounding rule and restarting the host, the rule and revision persisted and the signed amounts went through the live calculation.
- The companion test project passed the TypeScript typecheck and 173 Playwright tests. Browser cases cover the four percentage exercises, shared settings, negative and tied amounts, rounding order, precision and downloadable records with the exact input and result.

## 2026-11-22, expanded curriculum

Local runs used macOS arm64, .NET SDK 10.0.402, Lean 4.35.0 and Chromium via Playwright 1.65.1.

- The independent syllabus list matched 225 positions in the 2026 grade 3 and grade 2 source table. The catalogue contains 306 mapped topics, 161 exercises and 393 questions.
- `npm run typecheck` and `npm test` in `qadiff-accounting-tools-test` passed 170 tests. The browser used the live ASP.NET Core and native Lean Core. All lesson reports matched the TypeScript reference for ledger rows, carry-forward candidates and every line of PL, BS and CS. The test project also supplied independent expected values for the reports and checked all 393 questions through the browser.
- The browser checks include an edited expense allocation in the eight-column workpaper, an interactive move along the break-even chart, a balanced journal with an incorrect example account, and a 390px search and navigation flow. API checks preserve large integer amounts across 100 entries and 2,000 lines, and compare concurrently submitted ledgers and a rejected over-limit input.
- The published local Release artifact served the three curriculum packs and browser assets from outside the source directory. It called Lean Core for the eight-column worksheet case and graded a full-width numeric answer.
- `lake build`, `lake exe core-tests`, the standard-axiom audit for 20 theorems, the protocol suite with 152 Core calls and the statement suite with 114 calls passed. The .NET SDK protocol regression and the C# linked statements demo also passed.

## 2026-11-22

Local checks passed on macOS arm64 with .NET SDK 10.0.402, Lean 4.35.0 and Chromium.

- Built the Web project with zero warnings and errors. Published a local Release build, started the DLL from outside the source tree, loaded the browser assets and queried the real Core through the calculation endpoint.
- Passed all 10 tests and the TypeScript typecheck in the sibling `qadiff-accounting-tools-test` project. The browser checks compare six lessons with independently computed account details and totals. They also cover entry edits and reset, journal and transfer imbalance, large integer amounts, and the 390px layout.
- Verified a batch of 12 concurrent calculation requests, an opening-only draft and rejected HTTP input against the local host.
- Passed the existing SDK protocol regression and C# linked statements demo with the rebuilt Core binary.

## 2026-11-21

Local checks passed on macOS arm64 with .NET SDK 10.0.402.

- `dotnet run --disable-build-servers -p:UseSharedCompilation=false --project tests/ProtocolRegression` passed. The stub covered linked statement decoding, malformed nested fields and collection elements, caller-input rejection, and a statement mismatch verdict.
- `dotnet build --no-restore --disable-build-servers -p:UseSharedCompilation=false examples/CSharpDemo/CSharpDemo.csproj` passed with zero warnings or errors.
- The original C# demo passed against the previously built Core executable using the original invocation.
- `dotnet run --no-build --project examples/CSharpDemo -- /absolute/path/to/accounting-core --statements` passed against the rebuilt Lean Core. The demo checked the links between net income, equity and closing cash, kept JPY and USD separate, and exercised a mixed payment, financing and an internal transfer. Core rejected a missing allocation and reported a mismatched closing cash candidate.
- The Python CLI forwarded the Core `examples/calculate-statements.json` fixture and checked the returned candidate. Changing JPY closing cash yielded `valid: false` with `CASH_FLOW_MISMATCH:JPY`.

## 2026-11-20

Local checks passed on macOS arm64 with .NET SDK 10.0.402.

- `dotnet build --no-restore --disable-build-servers -p:UseSharedCompilation=false examples/CSharpDemo/CSharpDemo.csproj` passed with zero warnings or errors.
- `dotnet run --disable-build-servers -p:UseSharedCompilation=false --project tests/ProtocolRegression` passed. The stub exercised malformed envelopes and well-formed input rejections in both SDK modes, malformed success payloads, a calculation result and a mismatch verdict.
- `dotnet run --no-build --project examples/CSharpDemo -- /absolute/path/to/accounting-core` passed against the local Lean Core executable.
- The Python CLI forwarded a check request to the same executable and returned `ok: true` and `valid: true`.
- After the draft and process refactor, the demo build, protocol regression, real-Core demo and CLI check passed again. The regression covered a nonzero subprocess exit with valid JSON on stdout and a diagnostic on stderr. The demo confirmed that a mutating policy leaves caller input intact.

## 2026-11-14

Date: 2026-11-14 (Asia/Tokyo). macOS arm64, .NET SDK 10.0.402, locally built Lean Core 4.35.0 executable.

- `dotnet build examples/CSharpDemo/CSharpDemo.csproj`: passed, zero warnings/errors, no external NuGet packages.
- `dotnet run --no-build --project examples/CSharpDemo -- /absolute/path/to/accounting-core`: passed.
- Demonstrated direct Lean calculation and checking a separately written C# dictionary/`BigInteger` implementation over the same snapshot.
- Rejected an incorrect closing amount, missing rows and duplicate rows.
- Applied an added draft adjustment and an account-replacing draft policy. A deliberately mutating policy did not change the retained before-image. Rejected an unbalanced policy proposal through Core's full validation gate.
- Calculated and checked an 80-digit amount and its full reversal, with zero closing carry and exact gross turnover.
- Python CLI forwarded the example request to the same Core executable and returned its JSON result successfully.

These are local executable integration checks, not a universal proof of the SDK, C# calculation or policy correctness. Cancellation/timeout handling exists in the SDK but has not had failure-injection coverage in this prototype. No hosted CI, package publication, production app, database, real customer data or GAAP/tax certification is involved.
