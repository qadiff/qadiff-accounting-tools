# Qadiff Accounting Tools

Web and command-line applications and a .NET SDK for the independently built **Qadiff Accounting Core**.

[Specification](docs/SPEC.md) · [Decisions](docs/scope-and-decisions.md) · [Validation](docs/validation.md) · [Applications](apps/README.md)

## Run the bookkeeping Web app

Build Accounting Core in its own repository. From this repository, point the Web app to the native executable with the statement, rate and closing operations.

```sh
ACCOUNTING_CORE_BIN=/absolute/path/to/accounting-core dotnet run --project apps/AccountingWeb
```

The Japanese worksheet uses 271 original exercises and 933 questions across the 2026 日商簿記 grade 3 and 2 syllabus and portable Grade 1 topics. Start from a blank journal or edit the worked postings, then view the trial balance, general ledger and linked PL, BS and CS calculated by Lean Core. [Bookkeeping worksheet](http://localhost:5080) · [Grade 1 scope](docs/grade-one-scope.ja.md)

Mark adjusting entries, check the workpaper, run the close and open the next period with the remaining permanent balances. The allowance exercise calculates the adjustment from the edited book and a supplied percentage. The register page calculates receivables, payables, FIFO or moving-average inventory and fixed assets, and reconciles their balances against the general ledger. [Close and carry-forward exercise](http://localhost:5080/?lesson=g3-closing-and-carryforward#closing) · [Registers](http://localhost:5080/registers.html)

The calculation settings page controls the Web service's percentage rounding. Choose 0 to 18 fractional digits, the rounding mode, and whether to round each line or the total. The initial setting retains 4 fractional digits. The rate page includes four additional practice problems and a downloadable JSON calculation record. [Calculation settings](http://localhost:5080/settings.html) · [Percentage calculation](http://localhost:5080/rates.html)

The independent `qadiff-accounting-tools-test` repository runs Playwright against this app and the real Core executable. [Learner guide](apps/AccountingWeb/guide.md) · [Syllabus coverage and evidence](docs/curriculum-evidence.ja.md)

## Run the C# example

The Web app serves a Japanese and English guide with setup and runnable SDK examples. [C# SDK guide](http://localhost:5080/sdk.html)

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
var closingRule = new ClosingRule(new[] { "revenue", "expense" }, "retained", "close-1");
var closed = await client.CalculateClosingAsync(input, closingRule);
var closingVerdict = await client.CheckClosingAsync(input, closingRule, closed);
```

For a rate of 2.12345%, supply the exact fraction and the target rounding scale. In this example the result `Amount` is `"2616090"` at scale 4, which is 261.6090.

```csharp
var rateInput = new RateInput("12320", 0, "212345", "10000000",
    new RoundingRule(RoundingMode.HalfAwayFromZero, 4));
var rateResult = await client.CalculateRateAsync(rateInput);
var rateVerdict = await client.CheckRateAsync(rateInput, rateResult);
```

`myCSharpResult` must describe the **same input snapshot**, including the same unit definitions/scales. A timeout, subprocess error, malformed response or rejected input raises an exception. A candidate mismatch returns a verdict with `Valid == false`.

`reporting` is a `StatementReporting` record with caller-supplied account kinds and cash activity allocations. Key each allocation by journal entry ID and zero-based posting index. Each unit has a linked profit and loss statement, balance sheet and cash flow summary of net amounts by activity. Check a candidate using the same input and reporting records.

`IDraftJournalPolicy` can propose added or replaced draft entries. It cannot alter the opening/unit definitions through that interface. The wrapper keeps a separate before-image and returns policy id/version, proposed input and result for caller-owned review/audit. It does not post, persist or certify regional compliance.

## CLI

```sh
python3 scripts/accounting_cli.py --core-bin /absolute/path/to/accounting-core < request.json
```

The CLI forwards JSON and preserves the Core response. Protocol version 1 includes statement, rate and closing operations and their corresponding checkers. Inspect `ok`/`valid` as well as process exit status.

## Development and distribution

Target .NET 10. The Web app, SDK and examples build with no external NuGet packages or Core source reference. During development, supply a local Core executable with the statement, rate and closing operations. A distributed build must pin a Core artifact or digest. Drafts and close records stay in the browser tab, and closing and register records can be saved as JSON. Only requests from this computer (a loopback address) can change the rounding settings; others get 403 `SETTINGS_LOCAL_ONLY`. The setting is shared by every user of the service, so publishing the app to several learners needs per-user settings or authentication, which this prototype does not provide. The Web service stores its rounding settings in a local settings file. Override its location with `ACCOUNTING_SETTINGS_PATH` or `Accounting:SettingsPath`. Each learner chooses a number culture on the settings page, which decides how typed numbers are read and how numbers are written; `Accounting:NumberCultures` lists the offered cultures, and the first (`ja-JP` by default) is the default. The learner also chooses the language, Japanese or English, for the pages, the lessons and the messages; the English comes from the dictionaries in `apps/AccountingWeb/translations/en`. `Accounting:MessageLanguages` lists the languages, and the first (`ja` by default) is the default. API clients choose it with the `Message-Language` header.
