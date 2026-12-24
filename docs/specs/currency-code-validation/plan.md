# Currency code validation - Implementation Plan
Spec: docs/specs/currency-code-validation/spec.md (status approved)
Execution mode: single-agent.

## Overview
Validation reports `Currency` when the parsed value is not three ASCII letters after trimming. The change is one condition in the shared validator, which upload, retry extraction and import from folder already call. The stored and passed-on value is not changed.

## Requirements
The spec is the source of the wording. "Valid currency" means: after removing leading and trailing whitespace, exactly three characters, each an ASCII letter `A-Z` or `a-z`.

- AC-1 (US-1): If the parsed currency is not a valid currency, then the invoice validation shall report the field name `Currency`, exactly once, as for a missing currency.
- AC-2 (US-1): When the parsed currency is a valid currency (for example `EUR`, `eur`, ` Gbp `), the invoice validation shall not report `Currency`.
- AC-3 (US-1): If an upload has a currency that is not valid and fits the stored currency column (16 characters), then the system shall return and store status `Invalid`, list `Currency` in the missing fields and in the "Missing required fields" message, and run no supplier matching, bank risk check, supplier creation or Exact posting.
- AC-4 (US-1): If a retried extraction yields a currency that is not valid and fits the stored currency column (16 characters), then the system shall set status `Invalid` with `Currency` in the "Missing required fields" message, and run none of the later steps of AC-3.
- AC-5 (US-1): If an import from folder yields a currency that is not valid, then the system shall return status `Invalid` with `Currency` in the "Missing required fields" message, and run no supplier matching.
- AC-6 (US-1): The system shall otherwise behave as before: the other required-field rules, the order of reported fields, and the currency value kept and passed on for a valid currency (as parsed, not trimmed or upper-cased).

## Affected modules & contracts
- `InvoiceFlow.Api`: `Features/Invoices/Validation/InvoiceParseResultValidator.cs` (the file's namespace is `...UploadInvoice`; leave it).
- `InvoiceFlow.Api.Tests`: one new validator test file and one or more tests in three existing files.
- Contracts: none changed.

## Architecture
The three callers already stop on a non-empty missing-fields list, before supplier matching:
- upload: `InvoiceUploadService.cs:96-113`
- retry: `InvoiceRetryService.cs:82-91`
- import from folder: `InvoicesController.cs:122-133`

No caller needs a code change.

## Tasks
### T1 Reject malformed currency codes in validation
- Action:
  1. Add the tests below first and run them; the invalid-currency cases must fail before the product change.
  2. In `InvoiceParseResultValidator.cs:33-36` replace only the `IsNullOrWhiteSpace` condition. Keep the `missingFields.Add` line, its position (last) and braces. Do not assign to `parseResult.Currency`.

     ```csharp
     var currency = parseResult.Currency?.Trim();

     if (currency is not { Length: 3 } || !currency.All(char.IsAsciiLetter))
     {
         missingFields.Add(nameof(parseResult.Currency));
     }
     ```

     Use `char.IsAsciiLetter`, not `char.IsLetter` (which accepts Cyrillic letters, EC-3).
  3. Tests, xUnit, in the existing style:
     - New `InvoiceParseResultValidatorTests.cs`, with an otherwise complete `InvoiceParseResult`:
       - `Validate_ShouldReportCurrencyOnce_WhenCurrencyIsNotValid` (`[Theory]`): `null`, `""`, `"   "`, `"EU"`, `"EURO"`, `"€"`, `"978"`, `"E1R"`, `"E U R"`, `"\u0415UR"` (Cyrillic first letter), a value longer than 16 characters. Assert the list equals `["Currency"]`.
       - `Validate_ShouldNotReportCurrency_AndKeepValue_WhenCurrencyIsValid` (`[Theory]`): `"EUR"`, `"eur"`, `" Gbp "`. Assert the list is empty and `parseResult.Currency` equals the input.
       - `Validate_ShouldKeepFieldOrder_WhenAllFieldsAreInvalid`: assert `SupplierName, InvoiceNumber, InvoiceDate, TotalAmount, Currency`.
     - `InvoiceUploadServiceTests.cs`: `UploadAsync_ShouldReturnInvalid_WhenCurrencyIsNotValid`. Parser returns a complete invoice with `"Euro"`. Assert response status `Invalid`, `MissingFields` equals `["Currency"]`, stored status `Invalid`, both messages equal `InvoiceMessages.MissingRequiredFields(["Currency"])` (adjust the argument type to its signature), stored `Currency` is `"Euro"`, and both outbox fakes have `EnqueueCallsCount == 0`.
     - `InvoiceRetryServiceTests.cs`: `RetryExtractionAsync_ShouldTransitionToInvalid_WhenCurrencyIsNotValid`. Same value and checks on status, message and stored `Currency`. Construct the service in the test so the outbox fakes can be asserted (`BuildService` at line 121 hides them).
     - `InvoicesControllerTests.cs`: `ImportFromFolder_ShouldReturnInvalid_WhenCurrencyIsNotValid`, copying the setup at line 1272. Assert status `Invalid`, `SupplierMatchMessage` equals the message for `["Currency"]`, `Currency` is `"Euro"`.
     - "No supplier matching / no bank risk check" (AC-3, AC-4, AC-5): in those three test files pass a file-scoped matcher (and, for upload and retry, a bank risk evaluator) that counts its calls, and assert the count is 0. Do not change the shared fakes.
- Module / Type: InvoiceFlow.Api, InvoiceFlow.Api.Tests / backend, test
- Skills: none (the installed engineering-paved-path skills are for TypeScript/React)
- Owned paths:
  - `InvoiceFlow.Api/Features/Invoices/Validation/InvoiceParseResultValidator.cs`
  - `InvoiceFlow.Api.Tests/Features/Invoices/Validation/InvoiceParseResultValidatorTests.cs` (new)
  - `InvoiceFlow.Api.Tests/Features/Invoices/UploadInvoice/InvoiceUploadServiceTests.cs`
  - `InvoiceFlow.Api.Tests/Features/Invoices/RetryExtraction/InvoiceRetryServiceTests.cs`
  - `InvoiceFlow.Api.Tests/Controllers/InvoicesControllerTests.cs`
- Covers: AC-1, AC-2, AC-3, AC-4, AC-5, AC-6
- Depends-on: -
- Acceptance:
  - Focused tests pass:
    - `dotnet test InvoiceFlow.Api.Tests/InvoiceFlow.Api.Tests.csproj --filter FullyQualifiedName~InvoiceParseResultValidatorTests`
    - `dotnet test InvoiceFlow.Api.Tests/InvoiceFlow.Api.Tests.csproj --filter FullyQualifiedName~InvoiceUploadServiceTests`
    - `dotnet test InvoiceFlow.Api.Tests/InvoiceFlow.Api.Tests.csproj --filter FullyQualifiedName~InvoiceRetryServiceTests`
    - `dotnet test InvoiceFlow.Api.Tests/InvoiceFlow.Api.Tests.csproj --filter FullyQualifiedName~InvoicesControllerTests`
  - Then the full suite has no failures other than the known one (see Testing strategy): `dotnet test InvoiceFlow.Api.Tests/InvoiceFlow.Api.Tests.csproj`
- Gotchas:
  - The upload service writes files under the current directory. Use the temp-directory setup and cleanup pattern at `InvoiceUploadServiceTests.cs:510-516`.
  - `InvoiceUploadService.cs:184` catches every exception, so assert the exact status and call counts.
- Commit: local, on the current branch `feat/sdd-plugin-trial`. No push, no PR, no AI attribution in the message.

## Parallel groups
[T1]

## Testing strategy
Unit tests cover the rule values; one test per entry point covers the effect. No integration tests and no real Claude API calls.
Known baseline failure on macOS, out of scope and not to be fixed: `LocalUploadedInvoiceFileStoreTests.SaveAsync_ShouldSaveFileToUploadedInvoicesFolder_AndReturnFullPath` (`/var` vs `/private/var`). Full-suite acceptance is "no failures other than this one".

## Risks & mitigations
- The `dotnet test` commands (the repo's commands with forward slashes, filter unquoted) were not run while planning, which is read-only. The implementer runs them; a command error is not a test failure.
- From the spec, not run: an invalid value longer than 16 characters probably still ends as `Failed` on a real database. Unchanged, possible follow-up.
- Review approval can still set any currency text (`InvoiceReviewService.cs:57`). Spec non-goal, possible follow-up.
- Existing fixtures use only `EUR`, `GBP`, `USD` or empty (checked by search for `Currency` in `*.cs`), so none should need changes.

## Open points
None blocking.
- `docs/specs/` was untracked in git at planning time. This plan does not decide whether the spec and plan are committed; T1's commit holds only its Owned paths unless the runner's own rules say otherwise.
- `CLAUDE.md` asks to explain files, changes and tests before editing. In this non-interactive run, T1 above is that explanation.

## Traceability
| AC | Task | Tests |
|---|---|---|
| AC-1 | T1 | `Validate_ShouldReportCurrencyOnce_WhenCurrencyIsNotValid` |
| AC-2 | T1 | `Validate_ShouldNotReportCurrency_AndKeepValue_WhenCurrencyIsValid` |
| AC-3 | T1 | `UploadAsync_ShouldReturnInvalid_WhenCurrencyIsNotValid` |
| AC-4 | T1 | `RetryExtractionAsync_ShouldTransitionToInvalid_WhenCurrencyIsNotValid` |
| AC-5 | T1 | `ImportFromFolder_ShouldReturnInvalid_WhenCurrencyIsNotValid` |
| AC-6 | T1 | `Validate_ShouldKeepFieldOrder_WhenAllFieldsAreInvalid`, `Validate_ShouldNotReportCurrency_AndKeepValue_WhenCurrencyIsValid`, existing suite |

## Red-flags check
- DAG: one task, ok.
- Owned paths: no overlap.
- AC covered: 6/6.
- Do-not-touch: no change to `IInvoiceParser`, `InvoiceParseResult`, `Program.cs`, migrations, CI/CD YAML or unrelated files; no new dependencies, no API keys, no real Claude API calls.
