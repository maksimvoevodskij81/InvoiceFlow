# InvoiceFlow.Api.Tests - Insights

## What Works

## What Doesn't Work

## Codebase Patterns

## Tool & Library Notes
- 2026-12-24 · `SaveAsync_ShouldSaveFileToUploadedInvoicesFolder_AndReturnFullPath` always fails on macOS, because the temp path comes back as `/private/var` and the test expects `/var`. Treat it as a baseline failure there, not as a regression. · evidence: InvoiceFlow.Api.Tests/Infrastructure/LocalUploadedInvoiceFileStoreTests.cs:35 (LocalUploadedInvoiceFileStoreTests)

## Decisions

## Recurring Errors & Fixes

## Session Notes
- 2026-12-24 · currency code validation · added the macOS baseline failure

## Open Questions
