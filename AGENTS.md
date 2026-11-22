# Accounting Tools

Canonical scope and behavior: `docs/SPEC.md`. Core's protocol is an external dependency, never a source tree to copy. CLI/.NET consumers and examples coexist with applications in `apps/`. Keep the Web worksheet's teaching scenarios in Tools and exercise the real Core in `qadiff-accounting-tools-test`.

Country-specific policy belongs in adapters here. A hook proposes draft entries, returns its identity/version, and passes the entire proposed input through Core validation. It may not bypass Core or assert that balance implies GAAP/tax compliance. Preserve the original proposal for caller-owned review/audit. Core is stateless; posting, authorization, concurrency, persistence and history protection belong to the consuming application.

Never load untrusted hook code. Keep external code execution and subprocess failures distinct from a calculation mismatch. Pin released Core dependencies; a sibling path is development-only. No secrets, real customer data, or ADR files. Do not publish without user authorization.
