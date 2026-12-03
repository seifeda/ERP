# DESIGN.md — ERP design system

Reference: [Impeccable](https://impeccable.style/) — *Operate* mode: familiarity, precision and restraint; the visual
world contributes **type, palette, density and one signature move**, never the navigation model or the controls.
Implementation: `src/ERP.UI` (tokens in `wwwroot/css/tokens.css`, components in `Components/`).

## World: "Ledger"
A calm, paper-and-ink working surface. Warm off-white ground, a deep ink-teal application rail, one teal action colour.
Feels like a well-kept book of accounts, not a dashboard template.

**Signature move — the balance line.** Wherever two sides must agree (debits/credits, PO/receipt/invoice, planned/actual),
a thin two-sided meter shows both totals converging and states the difference in words ("Out of balance by 120.00 ETB").
It appears in the journal editor footer and is reused by later modules (3-way match, cycle counts, reconciliation).

## Colour (OKLCH)
| Role | Token | Value |
|---|---|---|
| Ground (content canvas) | `--color-ground` | `oklch(0.982 0.006 85)` |
| Surface (panels, tables) | `--color-surface` | `oklch(0.997 0.002 85)` |
| Surface sunken (toolbars, table header) | `--color-surface-sunken` | `oklch(0.958 0.008 85)` |
| Rail (app navigation) | `--color-rail` | `oklch(0.29 0.045 200)` |
| Rail text / muted | `--color-rail-text` / `--color-rail-muted` | `oklch(0.96 0.01 200)` / `oklch(0.78 0.03 200)` |
| Text primary / secondary | `--color-text` / `--color-text-muted` | `oklch(0.24 0.015 85)` / `oklch(0.47 0.015 85)` |
| Border / strong border | `--color-border` / `--color-border-strong` | `oklch(0.89 0.01 85)` / `oklch(0.80 0.012 85)` |
| Action (primary buttons, links, focus, selection) | `--color-action` | `oklch(0.50 0.105 200)` |
| Success / Warning / Danger / Info | `--color-success` … | `oklch(0.50 0.12 150)` / `oklch(0.50 0.11 70)` / `oklch(0.52 0.17 27)` / action |

Rules: the accent is spent only on primary actions, current selection, focus and links. State colours appear only where
they carry meaning and always with a text label or icon. Body text ≥ 4.5:1, controls/icons/focus ≥ 3:1. Light theme first
(office use, long sessions); a composed dark theme comes in Phase 6, not an inversion.

## Typography
- One family: **IBM Plex Sans** (400, 500, 600), self-hosted in `ERP.UI/wwwroot/fonts`. **IBM Plex Mono** only for codes and document numbers.
- Fixed rem scale, ratio ≈ 1.15: `--text-xs` 12px · `--text-sm` 13px · `--text-md` 14px (tables, dense forms) · `--text-base` 15px (body) · `--text-lg` 17px · `--text-xl` 20px · `--text-2xl` 24px (page title).
- `font-variant-numeric: tabular-nums` on every number; amounts right-aligned.
- Headings `text-wrap: balance`; prose `text-wrap: pretty`, max 72ch. Tracking never below -0.02em.

## Space, shape, elevation
- 4 px grid: `--space-1` 4 · `2` 8 · `3` 12 · `4` 16 · `5` 24 · `6` 32 · `7` 48.
- Radius: controls 6px, panels 10px, badges 999px (small only).
- Elevation is declared once: panels use a 1px border and no shadow; overlays (menus, dialogs, toasts) use a soft offset shadow and no border.
- No cards inside cards, no eyebrow labels above headings, no gradient text, no side-stripe accents, no glass.

## Layout
- Shell: fixed left rail (232px, collapses to 64px icons < 1100px, off-canvas < 720px) + top bar (breadcrumbs, search, user) + content.
- Page = `PageHeader` (title, short description, primary/secondary actions) → optional filter `Toolbar` → content.
- Lists use `DataTable`; detail views use a two-column `FieldGrid`; forms use a single column ≤ 720px with grouped `FormSection`s.

## Components (all in `ERP.UI`)
`Icon`, `Button` (primary / secondary / ghost / danger, sizes sm/md, loading), `PageHeader`, `Toolbar`, `Panel`,
`DataTable<T>` (sortable headers, sticky header, numeric columns, row click, skeleton + empty state), `StatusBadge`,
`Amount`, `EmptyState`, `Skeleton`, `Banner` (info/success/warning/danger), `FormField`, `FormSection`, `FieldGrid`,
`BalanceLine`, `Toaster` + `ToastService`, `Dialog` (native `<dialog>`, only for destructive confirmations).

Every interactive component implements default, hover, focus-visible, active, disabled, loading and error states.

## Motion
150–200 ms ease-out on state changes only (hover, expand, toast). No page-load choreography.
`prefers-reduced-motion: reduce` removes all transitions.

## Copy
Buttons name the action ("Post entry", "Close period"). Errors say what went wrong and how to fix it
("Entry date 2026-11-14 falls in a closed period (Nov 2026). Choose a date in an open period or reopen it.").
Empty states teach the next step ("No accounts yet. Start with a standard chart or add your first account.").
