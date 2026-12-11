# CODE STANDARDS

## Multiplayer-Ready Gameplay Architecture (Future Requirement)

The game is intended to support online co-op first and competitive multiplayer later. This is an architectural constraint for all future gameplay changes; it does **not** authorize implementing networking until explicitly requested.

- **Never assume a single player.** Do not introduce new global single-player access patterns such as `Player.Instance`, static player references, or hard-coded assumptions that only one player/actor exists. Resolve the relevant actor through an explicit owner, context, or injected reference.
- **Separate gameplay rules from input.** Health, damage, weapon firing, ammunition, and other gameplay operations must expose input-independent APIs. Keyboard, touch, AI, and future network commands should invoke those APIs through separate input/command adapters; gameplay systems must not read device input directly.
- **Keep authority boundaries explicit.** Do not make health or firing outcomes depend on a particular local input source. Keep the actor/instigator responsible for an action explicit so future co-op and competitive modes can distinguish who caused it.
- **Do not use `Time.timeScale = 0` as a gameplay control mechanism.** It may be used for local UI/pause presentation where appropriate, but gameplay, health, firing, cooldowns, AI, and actor state must not rely on setting global time scale to zero. Use explicit state and the appropriate time source instead.
- **No networking implementation by implication.** Do not add networking packages, transports, sessions, replication, matchmaking, or online services as part of unrelated changes. Preserve these architectural boundaries until a dedicated networking task is approved.
