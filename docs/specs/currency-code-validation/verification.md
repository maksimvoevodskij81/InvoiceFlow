# Plan verification: docs/specs/currency-code-validation/plan.md - PASS

Range `dda4e9d..da21e8b`, branch `feat/sdd-plugin-trial`. All 6 AC are done. The only test failure is the known baseline one.

## Traceability

Test files are under `InvoiceFlow.Api.Tests/`. The product code is `InvoiceFlow.Api/Features/Invoices/Validation/InvoiceParseResultValidator.cs:33-38` (`Validator` below). All code and tests are in commit `da21e8b`.

| Item | Task | Status | Evidence (code, test; all tests passed) |
|---|---|---|---|
| AC-1 invalid currency reports `Currency` once | T1 | done | `Validator`: trim, length 3, `char.IsAsciiLetter`. `Features/Invoices/Validation/InvoiceParseResultValidatorTests.cs:20` `Validate_ShouldReportCurrencyOnce_WhenCurrencyIsNotValid`, 11 cases (all of EC-1, EC-2, EC-3, EC-5). The list must equal `["Currency"]`. |
| AC-2 valid currency is not reported | T1 | done | Same file, `:40` `Validate_ShouldNotReportCurrency_AndKeepValue_WhenCurrencyIsValid` (`EUR`, `eur`, ` Gbp `). |
| AC-3 upload | T1 | done | `InvoiceUploadService.cs:96-111` returns before matching. `Features/Invoices/UploadInvoice/InvoiceUploadServiceTests.cs:1184` checks response and stored status, missing fields, both messages, stored `Euro`, and 0 calls to matcher, bank risk and both outboxes. |
| AC-4 retry | T1 | done | `InvoiceRetryService.cs:82-89` returns early. `Features/Invoices/RetryExtraction/InvoiceRetryServiceTests.cs:122` checks status, message, stored value and the same 0 calls. |
| AC-5 import from folder | T1 | done | `InvoicesController.cs:122-132` returns early. `Controllers/InvoicesControllerTests.cs:1315` checks status, message, `Euro` and 0 matcher calls. |
| AC-6 other behaviour is the same | T1 | done | The diff changes only the currency condition, and nothing assigns `parseResult.Currency`. `InvoiceParseResultValidatorTests.cs:58` checks the order of all 5 fields, `:40` checks that the value is kept. The existing tests pass. |

The tests prove the AC. The counting matchers return a successful match, so a missing early return would raise the call counts. The exact status assertions also catch a swallowed exception.

## Commands run

- `dotnet test InvoiceFlow.Api.Tests/InvoiceFlow.Api.Tests.csproj`: 231 passed, 1 failed, 2 skipped, 234 total.
  - The failure is `LocalUploadedInvoiceFileStoreTests.SaveAsync_ShouldSaveFileToUploadedInvoicesFolder_AndReturnFullPath` (`/var` vs `/private/var`), the known baseline.
  - The skipped tests are the 2 opt-in Claude integration tests. No real API was called.
- The same project with `--no-build`, filtered to names with `Currency` or the validator test class: 19 of 19 passed.
- The plan's four per-class filters were not run one by one by the verifier. The full run covers those classes.

## Scope

- 7 files changed: the 5 owned paths (`da21e8b`), and `spec.md` and `plan.md` (`c4d0261`).
- The working tree was clean before and after the test run.

## Implicit checks

- Errors swallowed: ok, no new `catch`.
- Input check at the boundary: ok, the new rule is that check.
- New behaviour has tests: ok.
- Type-escape hatches, `.skip`, `.only`: ok. One `currency!` in a test, needed to pass the `null` case.
- Contracts, `Program.cs`, migrations, CI/CD: not changed.

## Notes

No gaps block the gate.

1. The plan asks to see the new tests fail before the product change. Code and tests are in one commit, so git cannot show this.
2. The risks named in the spec remain. An invalid value longer than 16 characters may end as `Failed` on a real database (not run), and review approval still accepts any currency text.

Not checked: real database behaviour.
