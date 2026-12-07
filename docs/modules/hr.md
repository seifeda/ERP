# Human Resources (HR) Module

## Repository review

The ERP is a .NET 10 modular monolith with a Blazor Server UI, tenant-scoped EF Core contexts, one schema per module, permission-based API policies, auditing through the outbox, and module contracts for cross-module reads/events. HR already contained a basic employee, leave, and payroll model; the former `departments` table and `Employee.DepartmentId` are legacy implementation details. New organization units are the authoritative hierarchy. Employee migration to stable organization and position IDs belongs to Phase 2 so existing employee data can be migrated safely. Do not create a second organization or department master in another module.

## HR roadmap and workflows

| Phase | Scope and primary workflow | Data / API / UI | Security, approvals, verification |
|---|---|---|---|
| 1 — Organization master (implemented foundation) | Create tenant organizations → effective-dated department/division/section/team tree → record audited restructuring → define grades and salary ranges → approve positions, reporting lines, requirements, and headcount | Organizations, OrganizationUnits, OrganizationStructureChanges, JobGrades, Positions in `hr`; `GET /api/v1/hr/organization/structure`, writes under `/organizations`, `/units`, `/job-grades`, `/positions`; `/hr/organization` chart and lists | `hr.organization.read/write`; all rows tenant-filtered and RLS protected; standard audit outbox; cross-module `IOrganizationDirectory` contract. `001_organization_master.sql` is an additive PostgreSQL migration. |
| 2 — Employee records (implemented foundation) | HR creates a profile and employment record, assigns a position and unit, then promotion/transfer/termination creates an effective-dated employment-history entry | Employee, EmploymentHistory, CompensationHistory, EmployeeQualification, EmployeeWorkExperience, EmployeeEmergencyContact, EmployeeDocument, EmployeeContract, EmployeeDisciplinaryAction; profile, assignment, salary, termination, and record endpoints; employee detail screen | Separate sensitive, employment, and compensation permissions; tenant-scoped audited writes; assignment checks org/unit/position and headcount; domain tests added. Maker-checker and secure object-store flows remain follow-up items. |
| 3 — Leave (foundation implemented) | Submit, approve, and reject leave; optionally configure annual per-type balances; approved single-year requests consume configured balances | LeaveRequest and LeaveBalance; `/leaves`, `/leave-balances`; request list and balance read API | `hr.leaves.approve`, `hr.attendance.read/write`; date and balance checks. Manager-chain approval, overlap checks, non-working-day calendars, carry-forward rules, and notifications remain follow-up work |
| 4 — Time and attendance (foundation implemented) | Record manual/mobile/device-source clock events, assign weekday shift patterns, request shift swaps, submit overtime for approval, request flexible work with an approval decision, and view date-range trends | AttendanceRecord, ShiftPattern, ShiftAssignment, ShiftSwapRequest, OvertimeRequest, FlexibleWorkArrangement; `/hr/attendance`; APIs under `/attendance`, `/shifts`, `/overtime`, `/flexible-work` | Tenant-filtered and RLS-protected records, GPS coordinate validation, work-date uniqueness, and idempotent external event key on clock-in. Device vendor adapters, configurable overtime rule tables, shift roster application after swap approval, corrections, schedule-aware hour calculations, and richer analytics remain follow-up work |
| 5 — Recruitment and onboarding (foundation implemented) | Request and approve vacancies against available approved position headcount; publish vacancy; register and assess candidates; schedule interviews and record feedback; issue/decide offers; convert accepted offer into employee and starter tasks | VacancyRequest, Vacancy, Candidate, JobApplication, CandidateInterview, JobOffer, OnboardingTask; `/hr/recruitment`; `/api/v1/hr/recruitment/*` and `/onboarding/tasks` | Dedicated recruitment, approval, offer, and onboarding permissions; tenant-scoped candidate PII and unique application/offer constraints; conversion checks position capacity and prevents repeat conversion. External careers portal, document upload/storage, interview panel scoring, offer expiry notifications, candidate self-service acceptance, and richer assessment tooling remain follow-up work |
| 6 — Performance | Open appraisal cycle; set goals/KPIs; self-assess; manager evaluates; review/approve; create improvement plan if needed | AppraisalCycle, Objective, Evaluation, Review, ImprovementPlan; goal tracking and manager dashboard | Employee self access; manager reporting scope; reviewer separation; cycle locking and immutable approved results |
| 7 — Learning and development | Assess skills/training needs; plan and budget programs; approve applications; record attendance and completion; evaluate effectiveness | TrainingProvider, Program, Session, Application, Attendance, Certification, DevelopmentPlan; course catalogue and history | HR/L&D permissions and manager approvals; budget checks, capacity limits, certification expiration notices |
| 8 — Benefits | Configure eligibility and plans; employee enrolls; approver verifies; record coverage and cost changes | BenefitPolicy, BenefitPlan, Eligibility, Enrollment, BenefitHistory; enrollment screens and reports | Sensitive-data permissions, effective dates, eligibility validation, approval and history |
| 9 — Workforce analytics | Snapshot staffing demand/supply, approved/occupied vacancies, turnover, retirement, skills, recruitment pipeline, and cost | Tenant-scoped read models and HR dashboards; export endpoints | Aggregated access by role and organization; define calculation dates and denominator; reconcile to employee/position source data |
| 10 — ESS and ERP integration | Employees maintain permitted profile fields, request leave/training/attendance changes, retrieve documents and see approvals; managers see only their reporting tree; publish events for downstream ERP modules | ESS pages, notification center, HR request inbox; contract queries/events for Finance, Procurement, Inventory, Projects, and Analytics | OIDC identity-to-employee mapping, explicit self/manager scopes, field-level compensation visibility, rate limiting, audit every mutation; integration and browser-flow coverage |

## Phase 1 schema relationships

```mermaid
erDiagram
  ORGANIZATION ||--o{ ORGANIZATION_UNIT : contains
  ORGANIZATION_UNIT o|--o{ ORGANIZATION_UNIT : parent
  ORGANIZATION ||--o{ POSITION : approves
  ORGANIZATION_UNIT ||--o{ POSITION : allocates
  JOB_GRADE o|--o{ POSITION : grades
  POSITION o|--o{ POSITION : reports_to
  ORGANIZATION ||--o{ ORGANIZATION_STRUCTURE_CHANGE : records
  ORGANIZATION_UNIT ||--o{ ORGANIZATION_STRUCTURE_CHANGE : changes
```

All primary keys are UUIDv7 and every business row has tenant and audit metadata. EF query filters provide application isolation; the deployment SQL enables PostgreSQL RLS. References remain inside the HR schema. Consumers in other modules use the HR Contracts query interface and must not join HR tables directly. `OrganizationUnit.Id` is the stable shared key. Changes are append-audited with before/after parent/name and effective date.

## Phase 1 API and current limits

All endpoints use `hr.organization.read` or `hr.organization.write`. Writes run through command handlers and FluentValidation, enforce organization/parent/grade/reporting-position ownership, reject duplicate codes, and write through the auditable tenant context. The initial UI can create organizations, units, grades, and positions, and view the tree, approved/occupied headcount, and structure history. Organization/grade/position edit commands and screens remain follow-up work. Unit restructuring records a change entry. Historical as-of tree reconstruction is not yet exposed; the current unit row represents the latest structure and the change table preserves transitions. Employee occupancy remains zero until Phase 2 assigns employees to positions.

## Phase 2 employee records

Employee rows retain their IDs while gaining optional organization, unit, and position references, personal/contact details, employment type, and termination fields. Optional assignment columns preserve legacy records. New hires may be linked to an approved position; transfers/promotions are effective-dated and append before/after history. Assignment and termination update occupied headcount. Salary changes append compensation history and emit an integration event. Profile sections cover qualifications/certifications, work experience, emergency contacts, contract metadata, document metadata/storage keys, and disciplinary decisions. Mutations require dedicated sensitive-data, employment, or compensation permissions and use tenant filters, RLS, and the existing audit outbox.

Apply `002_employee_records.sql` after the organization migration. It seeds baseline employment and compensation history for existing employee rows without changing IDs. Document and contract storage keys are metadata only: upload, download authorization, retention, and an object-store adapter remain follow-up work. Maker-checker for compensation and employment changes also remains follow-up work.

Apply `003_leave_time_attendance.sql` after `002_employee_records.sql`. The attendance page is `/hr/attendance`; its navigation entry requires `hr.attendance.read`. Clock capture and time-clock ingestion use the attendance endpoints, with `source=Mobile` plus latitude/longitude for remote check-ins and an optional external event ID for deduplication. The current shift model stores recurring weekday patterns and effective-dated employee assignments. Shift-swap requests and flexible-work requests support approve/reject decisions, but approval does not yet rewrite the roster. Overtime multipliers are supplied on each request; configurable policy rules and downstream payroll integration are not yet implemented. Absence metrics count approved calendar leave days and attendance records, so they are an initial operational trend, not a schedule-adjusted absence rate.

Apply `004_recruitment_onboarding.sql` after `003_leave_time_attendance.sql`. The `/hr/recruitment` page covers position vacancy requests, requisition decisions, vacancy creation/publication, application registration and stage review, offer preparation/decision, offer conversion, and onboarding-task completion. Interviews and feedback are available through the API. Candidate profile references are metadata only; secure CV storage, external applicant sign-up, candidate self-service offer acceptance, notifications, and interviewer panel workflows are follow-up work. Offer conversion creates the employee, employment/compensation history, occupancy update, employee-onboarded integration event, and five initial onboarding tasks in one database save.

## Delivery and operational sequence

1. Back up the target database and apply `001_organization_master.sql`, `002_employee_records.sql`, `003_leave_time_attendance.sql`, then `004_recruitment_onboarding.sql`, once each after the `hr` schema exists.
2. Deploy the application and grant organization, employee, attendance, shift, overtime-approval, recruitment, offer, onboarding, and compensation permissions to intended roles.
3. Create organizations, units, grades, and positions; onboard employees into approved vacancies and review the legacy history backfill.
4. Verify employee counts and history baselines before removing the legacy department table in a later migration.

## Verification plan

Run the solution build, HR domain tests, handler tests for assignment, termination, capacity, and history, API integration tests against PostgreSQL/RLS, and architecture tests. Add approval, self-service access scope, event idempotency, and end-to-end coverage in subsequent phases.
