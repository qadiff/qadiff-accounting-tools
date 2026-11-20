# Accounting Tools

Canonical scope and behavior: `docs/SPEC.md`. Core's protocol is an external dependency, never a source tree to copy. The initial deliverables are CLI/.NET consumers and examples; `apps/` reserves future accounting applications.

Country-specific policy belongs in adapters here. A hook proposes draft entries, returns its identity/version, and passes the entire proposed input through Core validation. It may not bypass Core or assert that balance implies GAAP/tax compliance. Preserve the original proposal for caller-owned review/audit. Core is stateless; posting, authorization, concurrency, persistence and history protection belong to the consuming application.

Never load untrusted hook code. Keep external code execution and subprocess failures distinct from a calculation mismatch. Pin released Core dependencies; a sibling path is development-only. No secrets, real customer data, or ADR files. Do not publish without user authorization.
