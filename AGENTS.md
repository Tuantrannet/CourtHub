# CourtHub — instructions for coding agents

This workspace contains `plan/` and `project/CourtHub/`. Before changing code, read:

1. `plan/01-TONG-QUAN-VA-LO-TRINH.md` — product and non-negotiable architecture.
2. `plan/04-KE-HOACH-TRIEN-KHAI.md` — ordered implementation backlog and acceptance gates.
3. `plan/03-TIEN-DO.md` — actual progress and blockers.
4. `plan/02-TU-KIEM-CHUNG.md` — later self-assessment; never mark skills as achieved merely because code runs.

The source is in `project/CourtHub/`. Work on the earliest unmet task. Use ASP.NET Core + EF Core/LINQ + PostgreSQL for business reads/writes; no stored procedures. PostgreSQL-specific DDL belongs in versioned EF migrations. Never expose booking write endpoints before tenant authorization and database overlap protection are verified. Keep tenant checks on the backend.

For every coding session: inspect current code, state the chosen slice, implement and verify it, review the diff, then update `plan/03-TIEN-DO.md` with commands/results, limitations and next task. Report missing environment or tests honestly. Do not claim a milestone or CV skill without its acceptance evidence. Do not commit secrets or real user data.

Keep the entire workspace (`AGENTS.md`, `plan/`, and `project/CourtHub/`) in `https://github.com/Tuantrannet/CourtHub.git`. After each independently complete and verified feature, review the diff and create a separate descriptive commit; do not wait for a whole module or combine multiple completed features into one commit. Push each such commit to `main` to show continuous progress. Before every push, state the target repository and branch, the commit contents, and verification results, then ask for and wait for the user's approval. Never present unfinished work as a completed feature.
