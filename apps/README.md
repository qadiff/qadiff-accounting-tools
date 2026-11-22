# Accounting applications

## Bookkeeping Web worksheet

`AccountingWeb` runs a Japanese worksheet for six scenarios with fixed opening balances and editable journal entries. The browser sends the draft to the ASP.NET Core app, which supplies the scenario's chart of accounts and calls the native Lean executable through the .NET SDK.

```mermaid
flowchart LR
    B["ブラウザー<br/>教材・期首残高・仕訳"] -->|"編集した仕訳"| W["Accounting Web<br/>科目・期首残高を組み立て"]
    W -->|"C# SDK / JSON v1"| C["Lean Core<br/>検証と財務3表の計算"]
    C -->|"PL・BS・CS"| W
    W -->|"科目別明細・集計"| B
    P["Playwright / Chromium"] --> B
```

The [learner guide](AccountingWeb/guide.md) contains the journal entries, the resulting statements and links to the official questions. [Start the Web app](../README.md#run-the-bookkeeping-web-app) from Accounting Tools or let the sibling Playwright project start it for a test run.

## Operational accounting applications

A posting application needs its own design for approvals, authorization, locked periods, durable storage, atomic updates, audit history and policy versioning. Country-specific accounting and tax rules belong with their supporting evidence and acceptance tests.
