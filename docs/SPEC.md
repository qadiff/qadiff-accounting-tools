# Tools initial specification

Status: local prototype 0.1.0. First deliverables are CLI, C# SDK and examples; future applications can coexist in this repository.

## External contract

Tools consumes Accounting Core JSON protocol version 1. It never copies or imports Core source from a neighboring folder. The executable path is explicit. Monetary values remain canonical integer strings, with `BigInteger` used by the independent C# example.

`CalculateAsync` returns the Core calculation result. `CheckAsync` returns a verdict for the supplied input/candidate pair, including `Valid == false` for a mismatch. A version 1 response with `ok: false` and an error message raises `CoreInputException`. Malformed responses raise `InvalidDataException`, including missing required fields or a rejection without an error message. Process failure and timeout also raise transport exceptions. The default request deadline is 30 seconds and cancellation terminates the process tree.

## Linked statements

`CalculateStatementsAsync(input, reporting)` returns the linked profit and loss statement, balance sheet and cash flow summary of net amounts by activity for each unit. `CheckStatementsAsync(input, reporting, result)` checks a candidate against the same ledger snapshot and reporting inputs, returning the same verdict type as `CheckAsync`. Both use the same error handling as the original operations. The CLI forwards the same requests as JSON.

The additive version 1 operations are `calculateStatements` and `checkStatements`. Both take the existing top-level `input` and a top-level `reporting` object with `accounts` and `cashAllocations`. The check request also takes the candidate as `result`. An account classification has an `account` and a `kind` of `cash`, `asset`, `liability`, `equity`, `revenue` or `expense`. Each cash allocation has an `entryId`, a zero-based `postingIndex` and `parts`. Each part has an integer-string `amount` and an `activity` of `operating`, `investing`, `financing` or `transfer`.

Report every nonzero journal cash posting exactly once. Its parts use distinct activities, match the posting sign and sum exactly to that posting's amount. Transfer parts cancel within each journal entry and unit. Opening balances, zero postings and noncash postings require no cash allocation. Core uses the caller's account and activity classifications. Determining the correct classifications and whether the statements meet jurisdiction-specific reporting rules remains the caller's responsibility.

Supply the period ledger with its adjusting entries and before transfers that close its profit and loss accounts. When using the result of a draft policy, assign cash allocations to the resulting posting positions.

## Draft policies

`IDraftJournalPolicy` supplies id/version and a function from draft entries to proposed entries. `CalculateDraftAsync` copies the original snapshot, supplies a different copy to the policy, copies its proposal, and passes the entire proposed snapshot to Core. Unit definitions and opening remain those of the original input. The wrapper returns before/proposed/result plus policy metadata.

Policy code is trusted application code; there is no uploaded script loader or arbitrary workflow engine. The caller determines draft vs posted status, authorization, approval and persistent audit. Policy metadata is not proof of identity or GAAP compliance.

## Future applications

Applications may add account catalogs, dates, period locks, approval and persistence. National accounting/tax policies can propose ordinary entries, with their applicable versions and evidence. Those features need separate specifications and tests before being marketed as implemented. A policy's entries balancing does not establish their recognition or measurement is lawful/correct.
