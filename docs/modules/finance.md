# Finance bank statement import

The reconciliation page (`/finance/reconciliation`) accepts CSV files up to 5 MB and 10,000 transaction rows. The header must include `bank_account,date,description,amount,currency,reference`; columns can appear in any order. Dates use `yyyy-MM-dd`, amounts use invariant decimal notation, and negative values represent withdrawals. Standard CSV quoting is supported.

Rows are deduplicated against existing rows for the same bank account, date, normalized description, amount, currency and reference. A repeated line is skipped. Import does not create accounting journals for bank fees or unmatched transactions.

For each unreconciled line, the board suggests up to three invoice payments with the same absolute amount and currency, compatible bank direction (receivable deposit or payable withdrawal), and a paid date within seven days. A matching reference ranks first. Suggested matches still require a user click, and the reconciliation command enforces amount, currency and direction for manual matches too.

New fiscal periods receive five close checklist items. Existing PostgreSQL periods receive the same checklist when `001_period_close_checklist.sql` is applied. Each item is a user attestation, and the period cannot close until every item is complete. Reopening a closed period resets its checklist. The `/finance/periods` page exposes the checklist and item completion controls.
