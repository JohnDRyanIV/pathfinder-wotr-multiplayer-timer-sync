# WotR multiplayer development

Start with [handoff](docs/dev/handoff.md) and `git status -sb`. Read [status](docs/dev/status.md) for evidence levels. Preserve uncommitted work. Keep local test copies, saves and logs untouched unless explicitly authorized. Debug deploys automatically. Use Release.

- Look up the specific symbol in [engine notes](docs/dev/engine-index.md) before tracing assemblies. Recheck changed binaries or contradicted findings. Use bounded searches and small raw log windows.
- [Synchronization](docs/dev/synchronization.md) covers ownership, lifecycle and rejected designs. Preserve local deterministic execution outside verified scope. Guard queued game work against stale state. Separate event occurrence, RNG and final outcomes in reports.
- Use [regression checks](tools/regression/README.md) and the project skill `wotr-desync` for paired traces. Save full failures locally. Report automated, archived, Harmony, same-PC and separate-PC evidence separately.
- Delegate only independent questions. Give each agent the known evidence, one scope and exclusive file ownership. Request short findings with paths, symbols and uncertainties. Avoid nested delegation. One coordinator owns builds, integration, live processes and final verification.
- Update the handoff after a change of direction. Update only affected evidence and engine rows. Keep private paths, game assets and machine-specific output out of tracked files.
