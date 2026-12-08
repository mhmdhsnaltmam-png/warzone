# Release Notes — Execution

## 2026-12-09
- Created isolated execution branch directly from feature/polish-models.
- Recorded architecture, system status, test limitations and asset licensing questions.
- No changes to main.
- Documentation-only stage; no gameplay code or protected UAV/drone assets modified.
- No APK is declared ready.

## Next release gates
- Verify protected-file hashes.
- Inspect terrain sampling and PlayerSettings.
- Correct spawn height using the terrain sampler, preserving CharacterController grounding.
- Add/repair automated source checks where possible.
- Run Unity compile/import and Android APK build for the exact candidate commit.
- Perform install/launch and gameplay checks when Android runtime is available.
