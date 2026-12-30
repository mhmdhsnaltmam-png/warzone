# WAR ZONE island review — local candidate, acceptance pending

Baseline [run 52626978759](https://github.com/mhmdhsnaltmam-png/warzone/actions/runs/52626978759), job 162855472665 succeeded on release/merged-test at d8353c8492f59cd1526d07942fcaa1af02fc1743. This matched the branch tip checked during review. The older main branch was excluded. No proof links the recording to this exact binary. The historical job does not validate the local changes on local/island-review. No push, CI, merge or APK build.

Unity 2022.3.62f1, URP 14.0.6, Android GLES3, ARM64 IL2CPP. WarZoneUrpSetup and AdaptiveGraphics are key configuration paths. Source tiers 0 through 3 specify scales 0.80/0.90/0.95/1, MSAA 1/1/2/4 and shadow ranges 0/35/65/100 m. Check effective settings after device selection and thermal changes. Existing WorldSurface and WarZonePbrTextureImporter paths use 1K Poly Haven maps, ASTC 5x5 normals and 6x6 other maps with anisotropy 4. Actual imported assets and resident mip levels remain unverified.

## Gameplay observations

[Screen_Recording_20261230_023156.mp4](https://drive.google.com/file/d/1qOfcjqEIRgZvrrmi74kIKhb0x0TGDEas/view), 1600 × 720, 37.077 s. Sampled at two-second intervals across the recording with extra transition and endpoint samples. Times are approximate. The subsequently supplied teaser is covered below. Compression, camera motion and capture cadence prevent reliable attribution of shimmer, blur or stutters from these samples.

|Seconds|Priority and observation|Probable contributors and local response|
|---|---|---|
|0–6|High. Aerial red roof surrounded by a rectangular bare patch, sparse horizon and distinct tree boundaries|ForestField plot exclusion and IslandCanopy far scatter. Shared species rules below. Plot exclusions and building coverage were revised in pass two. Inspect remaining gaps.|
|6–18|High. Bright lime crowns against dark uniform conifers, repeated bands of similar shapes|ForestFoliage, ForestField and IslandCanopy. Changed geometry and leaf response. Check backlit edges and LOD swaps.|
|18–26|Medium. Repeated clearings and isolated buildings in haze|Plot masks and distant coverage need camera-matched inspection. Red labels near 22 s may be intended UI and were retained.|
|26–28|Review. Drone to character transition with possible HUD overlap|Check camera and HUD ownership at normal speed. No confirmed persistent UI defect. Camera collision change below is independent.|
|28–33|High. Pale ground, limited grass and contact cues, repetitive pine layers|IslandGround, GrassField, ForestField and SkyDome. Added variation. Verify tier, map bindings, shadow receiver and actual sun state before attributing missing grass to art.|
|34–37.077|Medium. Straight repetitive trunk bases and sparse understory|ForestField root geometry and GrassField variation. Foot contact, camera jitter and stride accuracy remain unmeasured.|

No clear coastal or mountain comparison in this clip. Water and highland changes follow the written art direction. No in-engine comparison yet.

## Change inventory and risks

Paths below are relative to Assets. All runtime effects await testing. No external assets added.

- Scripts/Core/ForestField.cs adds flared three-ring trunks, variable branch skirt, reach, angle and droop, and offset asymmetric broadleaf crowns. Six sides give 21 vertices and 24 triangles per trunk. Root flares can extend beyond the collision capsule. Startup synchronously builds near cells within collision reach and queues the remainder. Check rapid vehicle entry and new-cell visibility.
- Scripts/Core/IslandCanopy.cs uses the near forest species classifier and revised height logic. Independent scatter still permits mismatched positions during transitions.
- Scripts/Core/GrassField.cs scales existing clumps in spatial patches on both rendering paths. Existing 16 m cells and 36 candidates remain. Tier zero disables grass and higher tiers have short coverage. Variation alone cannot fix absent grass.
- Scripts/Core/IslandTerrainStreamer.cs introduces warped ridges above 34 m before grading and updates the grid version. At full strength offsets range from −11.04 to +11.96 m. Regenerate the grid with IslandGridBake on import. Check every highland spawn, grade, bridge, prop, vehicle route and collision seam. Never mix baseline and candidate terrain in a multiplayer test. Coastline and river layout unchanged.
- Resources/Shaders/ForestFoliage.shader reduces strong green chroma. Editor/ForestAtlasImporter.cs requests trilinear filtering. Reimport the atlas and check foliage edge stability, mip bleed and bandwidth.
- Resources/Shaders/IslandGround.shader blends a rotated second soil sample with explicit gradients at detail 2 and above. Test extra fragment cost, tint, normal alignment and far aliasing.
- Resources/Shaders/IslandWater.shader varies shoreline wash with waves. Check foam intersections, shallow water and reflections in motion. No replacement ocean simulation.
- Scripts/Core/SkyDome.cs lowers training daylight elevation from 38 to 26 degrees and adjusts warmth. Compare with synchronized dusk. Longer shadows may expose cascade resolution limits.
- Scripts/Core/AdaptiveGraphics.cs resets partial measurement and recovery windows on pause, focus loss or a stall over 500 ms. Existing tier steps remain. Test sustained load, recovery and repeated stalls that might postpone adaptation.
- Scripts/Player/CameraRig.cs remembers a fully obstructed first frame for smooth release. Check corners, walls and abrupt turns at 30/60/120 Hz.
- Scripts/Player/SoldierModel.cs scales locomotion cadence above sprint speed up to 1.25×. No clip replacement. Validate reverse motion, boosted movement, prone, jump, aim and network corrections. 197 tracked FBX files and generated controller paths including Phase1AssetImporter require Unity inspection. No exhaustive avatar, clip, retargeting, foot IK or outfit validation.
- Scripts/Core/IslandReview.cs and its .meta add opt-in measurement and capture. Docs/ISLAND_REVIEW.md records this review.

## Second local pass against WAR-ZONE-Trailer-AR.mp4

The attached 480 × 854, 24 fps reference runs 10.5 seconds. Samples at one-second intervals show rocky headlands and stacked ridges at 0–2 s, a parachutist over a winding river and varied canopy at 3–4 s, and a low camera looking over gravel towards soldiers and vehicles at 5–7 s. The last samples show the title. None of these shots represents captured Unity output.

- IslandTerrainStreamer.cs now also forms broken headlands at radii 1680–1900 m with up to 54 m of extra relief before grading. The mouth guard and the original outer sea falloff remain. The island outline was not redrawn. Inspect slopes, highland props, river crossings and the beach from the air after rebaking.
- ForestField.cs removes the unused 80 m grid exclusion from tree scattering. Both forest ranges use irregular buffers around actual sites and keep existing road, spawn, runway and vehicle exclusions. Near understory eligibility rose from one seed in eight to one in four. New trunks change collision in previously empty plots. Check routes and client parity on identical revisions. IslandNature still uses the old grid in rock placement.
- GrassField.cs generates a shared chipped stone mesh with 15 vertices and 21 triangles using the existing rock texture. Up to 256 instances in one submission on instanced tiers 2–3. Small stones have no gameplay collision. Inspect tuft overlap, steep ground, scale changes at the batch refresh and GPU cost.
- Tools/art/build_island_skyline.py now handles non-indexed primitives and large backdrop trimming. Assets/Resources/Real/IslandSkyline.bytes adds 22 Nb models derived from existing assets. IslandSkyline.cs applies the same floor drop as ProximityProp. Original full-detail interiors and interaction assets are unchanged. Binary parsing verified 29 model keys covering 108 placements, 15,114 new unique triangles and 33,412 additional triangles if every added placement is submitted. Two generations produced identical SHA-256 results. The original seven model records are byte-identical. Check holes from area filtering, dissolve, floor alignment, destruction and cost above the city.
- IslandWater.shader uses air-water Fresnel reflectance without the old minimum reflection override for screen-space hits. Verify reflection contrast against the near bank and distant sky. No new reflection captures.
- CameraRig.cs filters pace for framing and FOV. Analytical half-second step checks agree at 30, 60 and 120 Hz. SoldierModel.cs applies shared acceleration and quicker stop blending. Net/NetLobby.cs separates grounded stride estimates from aircraft audio and rejects large one-frame jumps. No protocol changes. Verify low frame rates, packet loss, turns, vehicle exits and foot slip with two clients. No new motion capture or character assets.

## Reproduction and regression protocol

1. Use two isolated Unity worktrees at the recorded SHA. Copy only IslandReview.cs and its meta to the baseline. Apply the entire patch to the other clean copy. Complete imports and grid generation. Resolve any Unity or GLES shader errors first. Verify the atlas and generated URP assets. Use the same training mode, seed, character, 60 FPS cap, tier, display resolution, FOV, weather and daylight state. Record actual scale, MSAA and shadow settings.
2. In Play Mode use War Zone/Review/Capture gameplay outside timed sessions. Retrieve PNG and pose text from Application.persistentDataPath. Save the baseline poses and manually reproduce the camera transform, player position and settings on the candidate. Check the drone uses the logged rig camera. Reject mismatched pairs. Record video separately.
3. Start above central city (XZ 0,0), face the airport (−1250,900), descend to the red-roof clearing, then traverse a dense forest edge. Save exact poses on first pass since the video lacks world coordinates. Repeat at an open road, building doorway, river bridge, ridge near (1280,−175) and shoreline. Capture both directions across LOD boundaries. Compare roots, silhouettes, shadows, tile repetition, water and skyline.
4. At each ground station run 10 s idle, 10 s walking, 10 s sprinting, 10 s stopping and reversing, 10 s rotating 360 degrees and 10 s crouch/prone/jump/land. Repeat on slopes and with a close camera. Check planted feet against ground marks. Compare local and remote playback on two clients with identical terrain. Repeat vehicle, UI, pickup, mode and outfit checks.
5. Use War Zone/Review/Measure 60 seconds in focused Play Mode. For a later explicitly authorized Android development build enable WZ_REVIEW. Sampling begins after the active player and 15 scaled seconds, with a 600 s window and 90,000-frame cap. Repeat the route ten times on S23 Ultra. Record battery, thermal state, refresh rate and quality changes. Repeat cold and warm runs. Discard interrupted or short windows.
6. Text output includes unscaled frame intervals summarized as mean FPS, p50/p95/p99/max milliseconds, reciprocal mean of slowest 1%, tier counts, GC0 and peak sampled Unity allocation every 60 frames. These are application intervals, not GPU times or total device memory. Check the 16.67 ms budget against sustained distributions. Use separate Profiler CPU/GPU, Memory Profiler, Frame Debugger and Android frame timeline passes for streaming, GC, batching, overdraw, shadows and presentation. Confirm overhead separately without recording.

## Evidence status

Local whitespace and tree-sitter syntax checks passed for changed C# and the three extracted HLSL fragment functions with branch macros and output semantics removed. These checks cannot resolve Unity APIs, shader variants or runtime behavior. No Unity editor, graphics device, ADB or physical target was available. No playable comparison, test footage, frame statistics or multiplayer results exist. Gates A through D and functional regression acceptance remain open. This report is a partial change log and test inventory. Building assets, ground clutter density, far-field continuity, contact lighting and full locomotion remain pending in-engine review.
