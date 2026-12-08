# Test Report

Date: 2026-12-09
Ref inspected: feature/polish-models @ 7a3575a788d1e7d5ccb793d3c91419d8363c7d01

## Results
| Check | Result | Evidence / limitation |
|---|---|---|
| Repository branch exists | PASS | GitHub branch search returned feature/polish-models |
| Execution branch created | PASS | Created from commit 7a3575a788d1e7d5ccb793d3c91419d8363c7d01 |
| Unity version | PASS | ProjectSettings/ProjectVersion.txt: 2022.3.62f1 |
| Android workflow source inspected | PASS | .github/workflows/build-android.yml |
| Unity compile workflow source inspected | PASS | .github/workflows/ci-compile-check.yml |
| Player/enemy/world source inspection | PASS | GameBootstrap, SoldierModel, CameraRig, EnemyAI, IslandTerrainStreamer, AdaptiveGraphics |
| Unity compile/import for execution commit | NOT RUN | No workflow dispatch was available through the connected GitHub actions tools in this session |
| Android APK build for execution commit | NOT RUN | No workflow dispatch available; do not reuse older APK as final |
| APK install/launch | NOT RUN | No Android device/runtime connected |
| Visual gameplay acceptance | NOT RUN | Requires device runtime; user requested no visual playtest until development stages are ready |
| Protected file integrity | PENDING HASH AUDIT | Must compare the four protected file blobs and all related assets against the base branch |
| Device performance (FPS/RAM/thermals) | NOT RUN | No target-phone profiler session available |

## Important distinction
A source inspection is not compilation. A Unity compile/import workflow is not an Android APK build. An APK build is not an install/launch test. Do not upgrade any result above without fresh evidence tied to the exact commit SHA.
