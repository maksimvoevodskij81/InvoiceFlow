# Currency code validation - Spec
Status: approved          Date: 2026-12-24          Source: user request (currency must be a three-letter ISO 4217 style code)

## Problem & goals
Any non-empty currency passes required-field validation today, so values such as `€` or `Euro` move on to supplier matching and posting.
- G1: A currency that is not a three-letter code is stopped by validation, in the same way as a missing one.

## Non-goals
- Checking the code against the real ISO 4217 list (`XYZ` passes).
- Normalising the value (trim, upper case) that is stored, returned or posted.
- Validating the currency a reviewer enters on review approval.
- Re-validating invoices already stored.
- Changes to the parser contract, extraction prompt, messages, response shapes or persistence schema.
- Changing how the currency value is stored, including values longer than the 16-character column.

## User stories
- US-1: As an invoice uploader I can see that an invoice with a malformed currency is invalid on `Currency`, so that it does not continue to matching or posting.

## Acceptance criteria (EARS)
"Valid currency" means: after removing leading and trailing whitespace, exactly three characters, each an ASCII letter `A-Z` or `a-z`.

- AC-1 (US-1): If the parsed currency is not a valid currency, then the invoice validation shall report the field name `Currency`, exactly once, as for a missing currency.
- AC-2 (US-1): When the parsed currency is a valid currency (for example `EUR`, `eur`, ` Gbp `), the invoice validation shall not report `Currency`.
- AC-3 (US-1): If an upload has a currency that is not valid and fits the stored currency column (16 characters), then the system shall return and store status `Invalid`, list `Currency` in the missing fields and in the "Missing required fields" message, and run no supplier matching, bank risk check, supplier creation or Exact posting.
- AC-4 (US-1): If a retried extraction yields a currency that is not valid and fits the stored currency column (16 characters), then the system shall set status `Invalid` with `Currency` in the "Missing required fields" message, and run none of the later steps of AC-3.
- AC-5 (US-1): If an import from folder yields a currency that is not valid, then the system shall return status `Invalid` with `Currency` in the "Missing required fields" message, and run no supplier matching.
- AC-6 (US-1): The system shall otherwise behave as before: the other required-field rules, the order of reported fields, and the currency value kept and passed on for a valid currency (as parsed, not trimmed or upper-cased).

## Edge cases
- EC-1: null, empty or whitespace only -> AC-1 (unchanged)
- EC-2: wrong length (`EU`, `EURO`), symbol (`€`), digits (`978`, `E1R`), inner space (`E U R`) -> AC-1
- EC-3: non-ASCII letters that look like Latin ones (for example Cyrillic `ЕUR`) -> AC-1
- EC-4: lower or mixed case, surrounding whitespace -> AC-2, AC-6
- EC-5: invalid value longer than 16 characters -> validation reports `Currency` (AC-1); the save outcome is unchanged from today
- EC-6: valid code padded with whitespace past 16 characters -> accepted: no handling (same as today)

## Inputs & provenance
| Input | Source | When missing |
|---|---|---|
| Currency | invoice parser result (LLM extraction in real mode, demo extractor in demo mode), on upload, retry extraction and import from folder | reported as missing `Currency` |

A failed extraction still ends as `ExtractionFailed` before validation, as today.

## Cross-module interactions
No new interaction or contract change. The three entry points (upload, retry extraction, import from folder) share the one validation, so all get the new rule.

## Non-functional
- NF-1: No new external calls (0) and no new dependencies (0).

## Untrusted inputs
The currency comes from a document through the LLM and is untrusted. The guard is AC-1. It is only compared, never interpreted.

## Open questions
None blocking, no clarification pending. Assumptions and risks to note:
- Non-blocking: on the real database, an invalid value longer than 16 characters probably fails on save and the upload ends as `Failed`, as today. This was read from the code, not run. A possible follow-up.
- Review approval can still set any currency text. A possible follow-up.
- Lower-case or padded valid codes reach Exact posting unchanged, as today.
- Existing test fixtures, demo and fake parsers use only `EUR`, `GBP`, `USD` or an empty value, so none should need changes.

## Traceability
| US / goal | AC |
|---|---|
| US-1 / G1 | AC-1 to AC-6 |

## Verification hints
- AC-1, AC-2, AC-6: unit tests on the validation with the values from EC-1 to EC-4.
- AC-3, AC-4: service tests checking status, message, stored record and that nothing was enqueued.
- AC-5: controller test on import from folder (the message is in the supplier match message).
