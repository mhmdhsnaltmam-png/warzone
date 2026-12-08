# WAR ZONE — HUD control layout and visual acceptance

Branch: `feature/polish-models`
Status: source-level layout record; Unity/device verification is still pending.

## Combat HUD placement

- **Left lower area:** movement joystick. It remains separate from all action buttons.
- **Left upper edge:** sprint, crouch and prone controls, aligned above the joystick.
- **Right lower edge:** primary fire button; jump, mini-drone, aim and reload sit in a compact arc above/left of fire.
- **Right upper edge:** settings and view toggle.
- **Right edge vertical rail:** weapon slots.
- **Upper-left edge:** health/armor and tactical radar; the field-map entry sits directly below the radar with a larger touch target, while weapon-upgrade remains below the status area.
- **Screen center:** reserved for crosshair, hit feedback and aiming only. No persistent gameplay action button is intentionally anchored here.
- **Pause/death/map overlays:** may use centered menu actions while the overlay is open; these are not combat HUD controls.

## Existing raised-button treatment

- Unity HUD buttons built by `CBtn`, `PBtn` and `PBtnAt` use layered shadow, rim, face and highlight graphics.
- `DepthButtonFeedback` gives pointer-down scale and face movement feedback.
- Large-UAV and mini-drone legacy GUI controls use cached beveled GUI textures. Mini-drone altitude controls occupy the upper-left strip above the movement-joystick hit area; the four UAV weapon/action controls remain in a lower-right 2×2 group.
- Combat actions use role-based face/rim tints so fire, jump, drone, aim, reload, stances, settings and view are visually distinguishable. These are **3D-like layered UI buttons**, not separate 3D mesh objects. A future true mesh-button pass needs purpose-built meshes/icons and touch hit-area validation; do not report that pass complete yet.
- Preserve every existing action and label/function: fire, jump, mini-drone, aim, reload, sprint, crouch, prone, settings, view, weapon selection, upgrade, map, UAV exit/camera/turn/gun/missile/bomb/scan, and mini-drone exit/camera/detonate/altitude.

## Map requirements

- Keep the tactical radar and the full-map entry on the upper-left edge.
- The current map overlay is only a schematic for the 450m test arena.
- The final island map must use the same world coordinates as terrain, roads, named districts, landmarks, safe-zone state and player position. Enemy markers must only show contacts that currently have line of sight to the player or were exposed by the large-UAV scan timer. The current radar and test-map now filter through the same reveal state.
- Drag and pinch zoom are implemented for the current overlay, but final island cartography and safe-zone integration remain outstanding.

## Performance and validation checklist

- [ ] Check all HUD controls on narrow/tall and wide device aspect ratios.
- [ ] Confirm safe-area insets and touch hitboxes do not overlap the joystick, fire button or one another.
- [ ] Confirm button press/release state survives pointer exit, app pause and UI overlay transitions.
- [ ] Confirm all controls remain at screen edges during combat and both UAV modes.
- [ ] Validate readability and touch target sizes on the actual target phone.
- [ ] Profile UI rebuilds, allocations and input latency on device.
- [ ] Replace beveled textures/layers with true 3D button meshes only if the additional draw calls and overdraw remain acceptable.

## Known source correction

A source review found the mini-drone altitude buttons referenced undeclared GUI dimension identifiers. The altitude-control rectangle now uses the local screen width/height and a locally calculated gap. This is a source correction only; it has not been Unity-compiled or tested on a phone.
