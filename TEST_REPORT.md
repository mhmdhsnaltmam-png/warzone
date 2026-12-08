# Test Report

Date: 2026-12-09
Source ref: feature/polish-models
Execution ref: feature/master-execution-2026-12-09b

| Check | Result | Evidence / limitation |
|---|---|---|
| Base branch exists | PASS | Branch search returned feature/polish-models |
| Correct execution branch | PASS | Created with base_ref=feature/polish-models |
| Unity version | PASS | ProjectVersion.txt reports 2022.3.62f1 |
| Main scene configured | PASS | EditorBuildSettings enables Assets/Scenes/Main.unity |
| Android minimum SDK | PASS | ProjectSettings asset reports 24 |
| Build workflows inspected | PASS | build-android.yml and ci-compile-check.yml |
| Player/enemy/world source inspected | PASS | GameBootstrap, PlayerController, SoldierModel, CameraRig, EnemyAI, terrain streamer |
| Unity compile/import for execution commit | NOT RUN | No workflow dispatch action exposed in the connected GitHub tools |
| Android APK build for execution commit | NOT RUN | No workflow dispatch action exposed |
| APK installation/launch | NOT RUN | No connected Android runtime/device |
| Visual gameplay acceptance | NOT RUN | Runtime not available |
| Protected-file hash audit | PENDING | Must compare UAV/drone file blob hashes and related assets to base |
| Device performance | NOT RUN | Requires profiler/runtime on target Android device |

## Test interpretation
Source inspection is not compilation. Unity compile/import is not an APK build. APK creation is not installation/launch. Never upgrade a result without fresh evidence tied to the exact tested commit.
