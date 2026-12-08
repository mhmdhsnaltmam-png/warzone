# Release Notes — Execution

## 2026-12-09 — Execution baseline and first repair stage
- Created isolated execution branch directly from feature/polish-models (base commit 0fe271b6bfb34ec142afa6adf5b4837a3f5d548c).
- Added the audit, system status, test, asset license and development status documents.
- Changed player spawn to use the island terrain height sampler.
- Deferred initial enemy spawning until after the district-builder startup frame; encounter points use sampled terrain height and enemies face the player.
- Added source smoke assertions for spawn behavior.
- Added a protected UAV/drone file integrity and path guard to both workflows.
- Expanded compile CI push filter to feature development branches.
- GitHub compare shows no protected UAV/drone files changed.
- No changes to main. No APK is declared ready.

## Next release gates
- Confirm CI compile/import result for the current head.
- Review logs and fix source/Unity errors.
- Validate player/enemy placement, visibility and combat in runtime.
- Continue gameplay systems and then build an APK for the exact release commit.
- Perform install/launch and gameplay checks when Android runtime is available.
