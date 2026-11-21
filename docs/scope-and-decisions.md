# Scope and decisions

## 2026-11-21

- Expose Core's additive linked statement operations through the existing versioned subprocess interface. Reuse the ledger input and verdict contracts and add typed reporting and result records.
- Require caller-supplied account kinds and cash posting allocations. Use Core's direct cash flow projection and validation without adding classification or jurisdiction policy to the SDK.

## 2026-11-20

- Derive both the draft entries and the proposed input's units and opening balances from the retained snapshot. Copy the policy's returned entries before submitting the complete proposal to Core.
- Classify a nonzero Core exit as a transport failure before interpreting stdout as a protocol response.

## 2026-11-19

- Require the version 1 response envelope and operation-specific payload in the .NET SDK. A well-formed Core rejection raises `CoreInputException`, malformed responses raise `InvalidDataException`, and a candidate mismatch returns a verdict.

## 2026-11-14

- User chose both CLI/SDK tooling and future accounting applications in this repository, starting with CLI/SDK.
- Consume Core through its explicit versioned JSON process interface. A sibling filesystem path is development-only and must not silently become a release dependency.
- Implement calculate/check client modes and a typed draft-policy seam. Always revalidate the whole proposal and retain its before-image.
- Use .NET 10 and standard-library JSON/process/BigInteger APIs. No external NuGet packages or hosted calculation service.
- No application database, authentication, posting UI, tax rules or production ledger is created in this initial work.
