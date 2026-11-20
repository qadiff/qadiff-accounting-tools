# Tools initial specification

Status: local prototype 0.1.0. First deliverables are CLI, C# SDK and examples; future applications can coexist in this repository.

## External contract

Tools consumes Accounting Core JSON protocol version 1. It never copies or imports Core source from a neighboring folder. The executable path is explicit. Monetary values remain canonical integer strings, with `BigInteger` used by the independent C# example.

`CalculateAsync` returns the Core calculation result. `CheckAsync` returns a verdict for the supplied input/candidate pair, including `Valid == false` for a mismatch. A version 1 response with `ok: false` and an error message raises `CoreInputException`. Malformed responses raise `InvalidDataException`, including missing required fields or a rejection without an error message. Process failure and timeout also raise transport exceptions. The default request deadline is 30 seconds and cancellation terminates the process tree.

## Draft policies

`IDraftJournalPolicy` supplies id/version and a function from draft entries to proposed entries. `CalculateDraftAsync` copies the original snapshot, supplies a different copy to the policy, copies its proposal, and passes the entire proposed snapshot to Core. Unit definitions and opening remain those of the original input. The wrapper returns before/proposed/result plus policy metadata.

Policy code is trusted application code; there is no uploaded script loader or arbitrary workflow engine. The caller determines draft vs posted status, authorization, approval and persistent audit. Policy metadata is not proof of identity or GAAP compliance.

## Future applications

Applications may add account catalogs, dates, period locks, approval and persistence. National accounting/tax policies can propose ordinary entries, with their applicable versions and evidence. Those features need separate specifications and tests before being marketed as implemented. A policy's entries balancing does not establish their recognition or measurement is lawful/correct.
