# Qadiff Accounting Tools

Web and command-line applications and a .NET SDK for the independently built **Qadiff Accounting Core**.

[Specification](docs/SPEC.md) · [Decisions](docs/scope-and-decisions.md) · [Validation](docs/validation.md) · [Applications](apps/README.md)

## Run the bookkeeping Web app

Build Accounting Core in its own repository. From this repository, point the Web app to the native executable with linked statement support.

```sh
ACCOUNTING_CORE_BIN=/absolute/path/to/accounting-core dotnet run --project apps/AccountingWeb
```

Open [http://localhost:5080](http://localhost:5080). The Japanese worksheet uses 161 original exercises and 393 questions to cover the 2026 日商簿記 grade 3 and 2 syllabus. Search by topic or account, edit entries and view the trial balance, general ledger, profit and loss, balance sheet and net cash flows by activity. The app calls Lean Core through the SDK for each journal calculation.

The independent `qadiff-accounting-tools-test` repository runs Playwright against this app and the real Core executable. [Learner guide](apps/AccountingWeb/guide.md) · [Syllabus coverage and evidence](docs/curriculum-evidence.ja.md)

## Run the C# example

Build Accounting Core in its own repository, then pass its native binary explicitly:

```sh
dotnet run --project examples/CSharpDemo -- /absolute/path/to/accounting-core
```

The example calls Lean's implementation, compares a separately written `BigInteger` C# implementation against the checker, deliberately corrupts output, and verifies draft hooks are followed by Core validation. Add `--statements` after the binary path to also calculate and check linked statements in two units, including a mixed cash payment and an internal cash transfer. This flag requires a Core executable that supports the statement operations. The example uses no external NuGet packages.

## SDK modes

```csharp
var client = new AccountingCoreClient("/absolute/path/to/accounting-core");
var result = await client.CalculateAsync(input);
var verdict = await client.CheckAsync(input, myCSharpResult);
var proposal = await client.CalculateDraftAsync(input, myPolicy);
var statements = await client.CalculateStatementsAsync(input, reporting);
var statementVerdict = await client.CheckStatementsAsync(input, reporting, statements);
```

`myCSharpResult` must describe the **same input snapshot**, including the same unit definitions/scales. A timeout, subprocess error, malformed response or rejected input raises an exception. A candidate mismatch returns a verdict with `Valid == false`.

`reporting` is a `StatementReporting` record with caller-supplied account kinds and cash activity allocations. Key each allocation by journal entry ID and zero-based posting index. Each unit has a linked profit and loss statement, balance sheet and cash flow summary of net amounts by activity. Check a candidate using the same input and reporting records.

`IDraftJournalPolicy` can propose added or replaced draft entries. It cannot alter the opening/unit definitions through that interface. The wrapper keeps a separate before-image and returns policy id/version, proposed input and result for caller-owned review/audit. It does not post, persist or certify regional compliance.

## CLI

```sh
python3 scripts/accounting_cli.py --core-bin /absolute/path/to/accounting-core < request.json
```

The CLI forwards JSON and preserves the Core response. For statements, use the protocol version 1 operations `calculateStatements` and `checkStatements` with a top-level `reporting` object. Inspect `ok`/`valid` as well as process exit status.

## Development and distribution

Target .NET 10. The Web app, SDK and examples build with no external NuGet packages or Core source reference. During development, supply a local Core executable explicitly. A distributed build must pin a Core artifact or digest. The Web app currently serves a local teaching worksheet with in-memory drafts.
