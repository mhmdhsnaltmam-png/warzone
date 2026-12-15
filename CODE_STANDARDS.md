# CODE STANDARDS

## ARCHITECTURE

- Give every script one clear responsibility. Prefer small, focused components and composition over large classes that own unrelated systems.
- Keep gameplay rules independent from presentation and device input. Expose clear APIs and use separate adapters for touch, keyboard, AI, and future command sources.
- Pass actor, owner, and dependency references explicitly through constructors, initialization methods, or context objects. Do not introduce new global player access, static player references, or single-player assumptions.
- Keep one authoritative writer for each gameplay value. Before changing a value, search the project for every script that reads or writes it; do not create competing writers.
- Prefer events and explicit state transitions for communication between systems. Subscribe and unsubscribe symmetrically, and avoid hidden cross-system side effects.
- Cache component and asset references. Do not repeatedly search the hierarchy or perform scene-wide lookups in frame loops.
- Keep actor/instigator identity explicit for damage, firing, interactions, and other actions. Keep authority boundaries independent of the local input device.
- Do not use `Time.timeScale = 0` to control gameplay, health, firing, cooldowns, AI, or actor state. It may be used for local pause/UI presentation only; gameplay state must be explicit.
- Do not add networking packages, transports, sessions, replication, matchmaking, or online services unless a separate networking task is explicitly approved.
- Preserve existing gameplay systems and their public behavior unless the task explicitly authorizes a change.

## PERFORMANCE

- Target stable 60 FPS on supported Android devices, with 30 FPS as an acceptable fallback when device limits require it. Prioritize frame-time stability and smooth gameplay over visual complexity.
- Avoid per-frame managed allocations: no `new`, LINQ, string concatenation/interpolation, boxing, iterator creation, or avoidable lambda/delegate creation inside `Update`, `LateUpdate`, or other frequently called frame loops.
- Cache references, reusable collections, buffers, and frequently used values. Do not call `GetComponent`, `Find`, `FindObjectOfType`, or perform hierarchy searches every frame.
- Use object pooling for frequently created and destroyed objects such as projectiles, hit effects, impact effects, and temporary audio objects. Avoid repeated instantiate/destroy cycles during combat.
- Prefer non-allocating physics queries where practical (`NonAlloc` APIs), reuse result buffers, and use correctly configured LayerMasks to avoid unnecessary collision checks.
- Reduce work for distant AI and entities: lower decision/update frequency with distance or relevance, skip unnecessary perception and animation work, and restore normal update rates when relevant again. Do not let reduced rates break state transitions or combat correctness.
- Avoid unnecessary work for distant drones, vehicles, weapons, and effects. Keep performance stable during large encounters, explosions, and simultaneous weapon/UAV activity.
- Use `Time.deltaTime` or the appropriate time source for frame-rate-independent movement and interpolation. Do not tie gameplay speed to frame rate.
- Avoid per-frame UI rebuilds and repeated layout/content changes. Update UI only when its displayed state changes; avoid allocations while refreshing HUD elements.
- Prevent unbounded object, collection, and temporary-file growth. Avoid repeated asset/resource loading; cache loaded assets and release owned resources when their lifetime ends.
- Measure before and after optimization on representative scenarios. Record relevant frame-time, FPS, memory, and CPU observations in `DEVELOPMENT_STATUS.md` when available; do not claim an optimization without evidence.

## CORRECTNESS AND SAFETY

- Validate external references and serialized dependencies before use. Handle missing references with a safe fallback and, when useful, one actionable warning rather than a crash or repeated warning spam.
- Check nullability at system boundaries and before using optional components, assets, actors, or scene objects.
- Pair every event subscription with unsubscription. Clean up coroutines, callbacks, pooled objects, and owned resources when objects are disabled, destroyed, respawned, or scenes change.
- Ensure initialization, respawn, outfit changes, scene reloads, and repeated enable/disable cycles do not leave stale references, duplicate listeners, or inconsistent state.
- Keep gameplay values under a single authoritative writer. Do not silently overwrite values owned by another system; coordinate through its API or events.
- Use safe bounds and validation for indices, counts, timers, and externally supplied values. Fail safely when optional content or assets are unavailable.
- Do not use `Debug.LogError` for routine diagnostics or investigation. Put temporary diagnostic logging behind a development-only flag, avoid log spam, and remove temporary diagnostics before committing.
- Never add on-screen diagnostic text to normal gameplay HUDs. Development-only diagnostics must remain isolated from player-facing UI.
- Do not commit generated logs, temporary files, local build outputs, credentials, or machine-specific configuration.
- Keep editor-only code inside `#if UNITY_EDITOR` guards. Use APIs compatible with the project's Unity 2022.3 baseline.
- Do not change collision, grounding, physics layers, or movement ownership without concrete evidence and explicit task scope.

## STYLE AND REVIEW

- Use clear, descriptive names for types, methods, fields, and events. Avoid ambiguous abbreviations and hidden behavior.
- Keep methods focused and short (preferably under 40 lines); extract cohesive operations when that improves clarity without creating unnecessary abstraction.
- Follow the existing project conventions and Unity lifecycle patterns. Keep `OnEnable`/`OnDisable` and initialization/cleanup responsibilities symmetrical.
- Avoid unnecessary comments; document intent, ownership, invariants, and non-obvious constraints where the code alone is insufficient.
- Keep changes minimal and scoped to the requested task. Do not perform unrelated refactors, asset changes, or formatting churn.
- Before editing, inspect the current branch and latest commit, read `DEVELOPMENT_STATUS.md` and this document when present, and search for all writers/readers of the values or APIs being changed.
- Review every change twice before committing:
  1. **Correctness review:** verify ownership, call sites, lifecycle, null handling, state transitions, compatibility, and that no competing writer or unintended behavior was introduced.
  2. **Regression/scope review:** inspect the complete diff for unrelated changes, performance regressions, multiplayer-hostile assumptions, temporary diagnostics, generated files, and violations of these standards.
- Run the repository's `source_smoke_check` and compile check before pushing code changes. A successful compile is not proof of successful gameplay; do not claim a gameplay fix until it is verified in owner-provided gameplay footage.
- Before pushing, provide a concise five-line risk review covering behavior/regression, ownership and lifecycle, performance/allocations, platform/build compatibility, and scope/temporary artifacts.
- Do not claim runtime success based only on static checks or compilation. Report exactly what was checked and what still requires in-game verification.

## MULTIPLAYER-READY GAMEPLAY ARCHITECTURE (FUTURE REQUIREMENT)

The game is intended to support online co-op first and competitive multiplayer later. This is an architectural constraint for all future gameplay changes; it does **not** authorize implementing networking until explicitly requested.

- **Never assume a single player.** Do not introduce new global single-player access patterns such as `Player.Instance`, static player references, or hard-coded assumptions that only one player/actor exists. Resolve the relevant actor through an explicit owner, context, or injected reference.
- **Separate gameplay rules from input.** Health, damage, weapon firing, ammunition, and other gameplay operations must expose input-independent APIs. Keyboard, touch, AI, and future network commands should invoke those APIs through separate input/command adapters; gameplay systems must not read device input directly.
- **Keep authority boundaries explicit.** Do not make health or firing outcomes depend on a particular local input source. Keep the actor/instigator responsible for an action explicit so future co-op and competitive modes can distinguish who caused it.
- **Do not use `Time.timeScale = 0` as a gameplay control mechanism.** It may be used for local UI/pause presentation where appropriate, but gameplay, health, firing, cooldowns, AI, and actor state must not rely on setting global time scale to zero. Use explicit state and the appropriate time source instead.
- **No networking implementation by implication.** Do not add networking packages, transports, sessions, replication, matchmaking, or online services as part of unrelated changes. Preserve these architectural boundaries until a dedicated networking task is approved.
