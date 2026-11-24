# Tools specification

The current local prototype is 0.1.0. This repository contains a CLI, C# SDK, examples and a Web worksheet.

## External contract

Tools consumes Accounting Core JSON protocol version 1. It never copies or imports Core source from a neighboring folder. The executable path is explicit. Monetary values remain canonical integer strings, with `BigInteger` used by the independent C# example.

`CalculateAsync` returns the Core calculation result. `CheckAsync` returns a verdict for the supplied input/candidate pair, including `Valid == false` for a mismatch. A version 1 response with `ok: false` and an error message raises `CoreInputException`. Malformed responses raise `InvalidDataException`, including missing required fields or a rejection without an error message. Process failure raises `InvalidOperationException`. The default request deadline is 30 seconds. When the deadline passes, the call raises `TimeoutException`; when the caller's token is cancelled, it raises `OperationCanceledException`. Both terminate the Core process tree. Responses with repeated property names are malformed.

## Linked statements

`CalculateStatementsAsync(input, reporting)` returns the linked profit and loss statement, balance sheet and cash flow summary of net amounts by activity for each unit. `CheckStatementsAsync(input, reporting, result)` checks a candidate against the same ledger snapshot and reporting inputs, returning the same verdict type as `CheckAsync`. Both use the same error handling as the original operations. The CLI forwards the same requests as JSON.

The additive version 1 operations are `calculateStatements` and `checkStatements`. Both take the existing top-level `input` and a top-level `reporting` object with `accounts` and `cashAllocations`. The check request also takes the candidate as `result`. An account classification has an `account` and a `kind` of `cash`, `asset`, `liability`, `equity`, `revenue` or `expense`. Each cash allocation has an `entryId`, a zero-based `postingIndex` and `parts`. Each part has an integer-string `amount` and an `activity` of `operating`, `investing`, `financing` or `transfer`.

Report every nonzero journal cash posting exactly once. Its parts use distinct activities, match the posting sign and sum exactly to that posting's amount. Transfer parts cancel within each journal entry and unit. Opening balances, zero postings and noncash postings require no cash allocation. Core uses the caller's account and activity classifications. Determining the correct classifications and whether the statements meet jurisdiction-specific reporting rules remains the caller's responsibility.

Supply the period ledger with its adjusting entries and before transfers that close its profit and loss accounts. When using the result of a draft policy, assign cash allocations to the resulting posting positions.

## Exact rates

`CalculateRateAsync(RateInput)` calls `calculateRate`. Supply the amount as a signed minor-unit string, its source scale, the numerator and a strictly positive denominator as integer strings, and a rounding rule with mode and target scale. Both scales range from 0 to 18. Passing scale 4 retains four fractional digits. Passing scale 0 produces a whole-unit amount directly from the original input.

`CheckRateAsync(RateInput, RateResult)` calls `checkRate` with the same input. The result contains the rounded minor-unit string, its scale, and the exact unreduced fraction before rounding. The SDK uses the same subprocess and error envelope as the ledger operations. The Web settings are defaults for the Web endpoints. SDK and CLI callers supply the rule relevant to each operation.

## Bookkeeping Web worksheet

The worksheet presents 271 original exercises and 933 questions on the 2026 日商簿記 grade 3 and 2 syllabus and the portable topics in Grade 1. Each ledger exercise supplies a JPY (scale 0) chart of accounts, balanced opening balances, an editable current-period draft, explanations and a source link. Grade 1 exercises have source tables and use stated terms, rates and policy choices. The learner can clear a worked journal and enter their own postings. [Grade 1 scope](grade-one-scope.ja.md)

- `GET /api/lessons` returns the catalog, source tables and question prompts. `GET /api/coverage` maps each tracked topic to the official PDF page and its exercise IDs. `GET /health` indicates the ASP.NET host is running.
- `POST /api/calculate` accepts `{lessonId, entries, opening?}`. Each entry contains `{id, memo, lines, isAdjustment?}` and each line contains `{account, side, amount, activity?}`. Side is `debit` or `credit`. Amount is a canonical positive integer string with at most 18 digits. Each cash line requires one activity. Divide a cash posting into separate lines if the transaction has multiple activities. The draft supports up to 100 entries with up to 20 lines each and a 256 KiB request body.
- The Web host resolves opening balances and classifications from the lesson, maps the draft to SDK inputs and makes one `CalculateWorksheetAsync` call, passing the ids of the entries with `isAdjustment` as the adjusting entries. The response includes the JPY `UnitStatements` fields, `ledger` with Core's rows and carry-forward, `matchesExample`, `worksheet` (this unit's rows, `profit`, `profitLine`, `totals` and `trialBalance`), `accountLedgers` and `entryTotals`, all from Core. A Core imbalance responds with HTTP 422 and identifies the entry. Transport failures and exhausted calculation capacity respond with HTTP 503.
- Journal comparison matches the multiset of entries after aggregating amounts within each entry by account, side and cash activity. IDs, memos, and the order of entries and lines are presentation details for this comparison. Browser drafts are independent for each exercise and start from the lesson defaults after a reload.
- `POST /api/lessons/{lessonId}/answers` accepts `{answers: {questionId: string}}` and returns the verdict, expected result and explanation for each submitted answer. Numeric answers use exact integers and accept digit separators and full-width digits. Numeric answers come from Core: each lesson's formulas are postfix expressions evaluated by Core's `calculateExpressions` over the lesson's example ledger (one call per lesson, cached after success). Answers derived from the books name Core's trial-balance and statement values (for example `closing:<account>` or `netIncome`) rather than repeating a number. The grader compares the learner's normalized integer with Core's value, which must be an integer; otherwise the lesson data is invalid and the endpoint reports `CORE_UNAVAILABLE`. C# validates only token syntax and performs no arithmetic. Choice questions use the permitted options.
- `POST /api/journal/totals` accepts `{lessonId, entries}` in the `/api/calculate` shape. It validates the draft like `/api/calculate` but does not require balance, and it skips a line with no account or an invalid amount. An unknown account is rejected (400 `INVALID_ACCOUNT`). It calls `CalculateEntryTotalsAsync` under the Core concurrency limiter and returns `{totals: [{entry, debit, credit, balanced}]}` for JPY, omitting an entry with no complete line. Errors map as for `/api/calculate` (400, 404, 503). The editor shows the totals of the entry being edited from this response.
- `GET /api/lessons/{lessonId}/break-even` serves lessons with a break-even chart (404 otherwise). It calls `CalculateCostVolumeProfitAsync` with the lesson's price, variable cost, fixed cost and maximum quantity, rounded half away from zero at scale 4, and returns Core's `rows` (quantity, sales, totalCost, profit), `maxAmount` and `breakEven` (exact and rounded quantity and sales; absent when the price does not exceed the variable cost).
- The browser displays Core's values and does no accounting arithmetic. The trial balance (with its totals row from `worksheet.trialBalance`), account ledger (`accountLedgers`), eight-column workpaper (`worksheet.rows` and `profitLine`, shown when an entry is marked as an adjustment) and linked PL, BS and CS are rendered from the `/api/calculate` response. The balance sheet's liabilities and equity total shows `assets.total`, which Core proves equal (guarantee G12). Core calculates the worksheet columns (the unadjusted balance is the ledger without the adjusting entries, and adjustments are gross turnover), the profit line, the running balances, the entry totals and the CVP table. The CVP exercise shows the row for the selected quantity and draws the chart from Core's rows; its only numeric conversion is to canvas pixel positions. The companion project's unit test rejects `BigInt`, `parseInt(` and `parseFloat(` in any script and `Number(` outside `cvp.js`.
- CS groups the period's net cash movements into operating, investing and financing activities. Cash transfers stay within cash and have zero net effect. The learner sets the activity; the lesson explains each suggested posting and classification. The app uses pre-closing journal snapshots.

Set `ACCOUNTING_CORE_BIN` (or the ASP.NET setting `Accounting:CoreExecutable`) to the absolute Core executable path. The default listener is `http://localhost:5080`. Tools builds independently of Core and the browser tests. The separate `qadiff-accounting-tools-test` project exercises the app with the real Core binary.

## Period close and next opening

The SDK's `CalculateClosingAsync(input, closing)` returns the generated transfer and the expanded ledger. `CheckClosingAsync(input, closing, result)` compares a candidate. `ClosingRule` passes the temporary account ids, a caller-specified clearing target and a fresh entry id. CLI callers forward the same v1 JSON.

The lesson's `POST /api/close-period` takes the same journal as `/api/calculate` plus `closingAccount`, an equity account from the lesson. Entries can carry `isAdjustment: true`. The operation calculates the original and adjusted balances and the adjusted PL, BS and CS, and returns the same `worksheet` and `accountLedgers` as `/api/calculate`. It adds `closingColumns`, one list per closing entry of `{account, debit, credit}` with the nonnegative column chosen by the sign of the canonical amount, so the browser only displays them. It then asks Core to clear revenue and expense balances into an income summary account and transfer the resulting net balance into the designated equity account. The returned ledger contains the two transfers when their amounts are nonzero. It supplies the next opening from the post-closing carry.

The lesson preserves its adjusted period statements after close and locks its journal in that browser session. Start the next period to send that closing response's `nextOpening` as the `opening` override for a new journal. An opening override allows one nonzero balance per known permanent account and is checked for balance by Core. Close records stay available while working in the same browser tab and can be saved as JSON with the input, before/after rows, statements and transfers. The integrating application is responsible for approvals, permanent posting, and period locks and reopening. It keeps the approved input associated with the resulting ledger state.

```mermaid
flowchart LR
  D[Current journal] --> U[Unadjusted trial balance]
  D --> A[Adjusted trial balance]
  A --> S[Period PL, BS and CS]
  A --> C[Core closing transfers]
  C --> N[Post-closing carry]
  N --> O[Next period opening]
```

## Allowance adjustment

`POST /api/adjust-allowance` accepts a lesson's journal and `allowanceRate` as a percentage string from 0 to 100. The configured lesson specifies the receivable, contra-asset, charge and reversal accounts. Core calculates the receivable and existing allowance balances. Core applies the supplied percentage, using the current rounding mode and the ledger's posting scale 0. The Web adapter proposes the balanced increase or release and verifies the expanded draft through Core before returning it. A zero difference has no proposed entry. The learner can add the proposal as an adjustment. The response keeps the exact rate inputs, result and rounding revision.

## Subsidiary ledgers and registers

`/registers.html` submits dated source rows to `POST /api/registers/calculate`. Select receivables, payables, inventory or fixed assets and supply the unit and its posting scale. Customers and suppliers are tracked by party and document, with partial settlements and credit adjustments. Inventory tracks quantities and receipt/pick costs by item using FIFO or moving weighted average. Fixed assets track acquisition, accumulated depreciation, residual and disposal by asset, with supplied straight-line periods and proceeds. Inventory and fixed-asset allocations round cumulative minor-unit cost using half-away rounding and post the incremental amount.

Core calculates the registers through `calculateRegister` (Core SPEC section 11): open document balances and overdue days, cost layers and issue costs, depreciation, disposal splits, gains and losses, the proposed ledger and the control reconciliation. The web adapter only maps the request and the result. It validates the request shape (identifiers, fields allowed per event kind, decimal format and scale, required periods and life), checks the as-of date and that opening rows come first, stably sorts events by date, chooses default offset accounts, converts decimal text to integer minor-unit strings (inventory quantities at scale 6) and dates to day numbers, maps Core's `CODE:eventId` rejections to HTTP 400 `INVALID_REGISTER`, and attaches dates to movements and drafts by event id. It performs no arithmetic or comparison on amounts or quantities.

The adapter submits the proposed ledger to Core, compares the resulting control balances with the detail and optionally compares them with separately entered general-ledger balances. A report contains dated source rows, proposed postings, movements, balances and reconciliation. The browser can save the report as JSON. Journal proposals and the browser's close records are worksheets. Authoritative posting, durable period locks and external integrations belong to the consuming application.

## Web rounding settings and practice

- `/settings.html` edits the service's shared default rounding. `GET /api/settings/rounding` returns `{mode, scale, basis, revision}`. `PUT` on the same path accepts `{mode, scale, basis}`. The initial configuration is `halfAwayFromZero`, scale 4, basis `total`, revision 1. Changing the rule increments the revision.
- Settings saves are serialized in the Web host and replace the local file atomically. The default file is `Qadiff/AccountingWeb/rounding.json` under the OS local application data directory. `ACCOUNTING_SETTINGS_PATH` or `Accounting:SettingsPath` specifies a path for that host.
- `/rates.html` uses `POST /api/rates/calculate` with `{amounts, percentage}`. Both accept decimal strings, with up to 20 input amounts and up to 18 fractional digits. Supply `"2.12345"` for 2.12345%. The host takes one settings snapshot and passes the exact fraction and rounding rule to Lean through the SDK. Basis `line` rounds each result before summing. Basis `total` sums the source amounts exactly before calling Lean once.
- The response records the input decimals, settings revision, each exact Lean input and result, and the final amount and scale. The calculator can download the response as JSON. For currency posting, run the original inputs at the posting scale to avoid double rounding.
- `GET /api/rates/exercises` lists four percentage practice cases. `POST /api/rates/exercises/{id}/check` accepts `{answer, revision}`. The grader compares the submitted decimal with the result calculated by Core from the lesson inputs and exact settings snapshot. HTTP 409 indicates the revision changed before grading. The original bookkeeping worksheets retain their stated exercise conditions.

## Draft policies

`IDraftJournalPolicy` supplies id/version and a function from draft entries to proposed entries. `CalculateDraftAsync` copies the original snapshot, supplies a different copy to the policy, copies its proposal, and passes the entire proposed snapshot to Core. Unit definitions and opening remain those of the original input. The wrapper returns before/proposed/result plus policy metadata.

Policy code is trusted application code; there is no uploaded script loader or arbitrary workflow engine. The caller determines draft vs posted status, authorization, approval and persistent audit. Policy metadata is not proof of identity or GAAP compliance.

## Future applications

Applications may add account catalogs, dates, period locks, approval and persistence. National accounting/tax policies can propose ordinary entries, with their applicable versions and evidence. Those features need separate specifications and tests before being marketed as implemented. A policy's entries balancing does not establish their recognition or measurement is lawful/correct.
