# Accounting applications

## Bookkeeping Web worksheet

`AccountingWeb` runs a Japanese worksheet for 161 exercises with fixed opening balances, editable entries, and 393 questions. The browser sends the draft to the ASP.NET Core app, which supplies the scenario's chart of accounts and calls the native Lean executable through the .NET SDK. Each mapped topic links to the applicable 2026 syllabus page.

```mermaid
flowchart LR
    B["ブラウザー<br/>教材・期首残高・仕訳"] -->|"編集した仕訳"| W["Accounting Web<br/>科目・期首残高を組み立て"]
    W -->|"C# SDK / JSON v1"| C["Lean Core<br/>検証と財務3表の計算"]
    C -->|"PL・BS・CS"| W
    W -->|"科目別明細・試算表・設問の答え合わせ"| B
    P["Playwright / Chromium"] --> B
```

Start the Web app from Accounting Tools or let the sibling Playwright project start it for a test run. [Learner guide](AccountingWeb/guide.md) · [Syllabus coverage](../docs/curriculum-evidence.ja.md) · [Start the Web app](../README.md#run-the-bookkeeping-web-app)

## Operational accounting applications

A posting application needs its own design for approvals, authorization, locked periods, durable storage, atomic updates, audit history and policy versioning. Country-specific accounting and tax rules belong with their supporting evidence and acceptance tests.
