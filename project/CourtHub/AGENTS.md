# CourtHub — instructions for coding agents

Before editing, read the shared plan in `../../plan/` (relative to this project root), in this order:

1. `../../plan/01-TONG-QUAN-VA-LO-TRINH.md`
2. `../../plan/04-KE-HOACH-TRIEN-KHAI.md`
3. `../../plan/03-TIEN-DO.md`
4. `../../plan/02-TU-KIEM-CHUNG.md`

If these files are missing, stop and report that the complete CourtHub package is not in the expected layout; do not invent project rules.

Start at the earliest unmet task. Business queries and updates use EF Core + LINQ with PostgreSQL; never stored procedures. PostgreSQL-specific DDL may be expressed in EF migrations. Keep authorization and tenant isolation in the API. Do not expose booking writes until tenant checks and a database constraint against overlapping active bookings are verified.

Complete one running, testable slice at a time. Review changes; record exact commands, results, blockers, and next task in `../../plan/03-TIEN-DO.md`. The self-assessment file is for the user after implementation, not a checklist to auto-pass. No secrets or real customer data in the repository.
