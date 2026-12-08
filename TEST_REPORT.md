# Test Report

Date: 2026-12-09
Base: feature/polish-models @ 0fe271b6bfb34ec142afa6adf5b4837a3f5d548c
Execution branch: feature/master-execution-2026-12-09b

| Check | Result | Evidence / limitation |
|---|---|---|
| Base branch exists | PASS | GitHub branch search |
| Execution branch based on correct ref | PASS | GitHub compare reports merge-base 0fe271b and behind_by=0 |
| Unity version | PASS | ProjectVersion.txt: 2022.3.62f1 |
| Main scene configured | PASS | EditorBuildSettings enables Assets/Scenes/Main.unity |
| Android package / min SDK | PASS | ProjectSettings: com.warzone.lastsurvivor / 24 |
| ARM64 | PASS | ProjectSettings AndroidTargetArchitectures: 2 |
| Android and compile workflows | PASS | Source inspected; protected-scope guard added |
| Player/enemy source edits | PASS STATIC INSPECTION | Terrain-based player spawn; enemy initial wave deferred; terrain-aware encounter Y |
| Protected file diff | PASS | GitHub compare changed-file list contains no protected UAV/drone path |
| Protected blob hashes | SOURCE BASELINE RECORDED | CI script pins exact baseline blobs; script has not been run in hosted CI yet |
| Source smoke checks | NOT RUN | No local Unity checkout/runtime; hosted run not confirmed |
| Unity compile/import | NOT RUN | No confirmed workflow run for current head |
| Android APK build | NOT RUN | No confirmed workflow run for current head |
| APK install/launch | NOT RUN | No connected Android runtime |
| Visual gameplay acceptance | NOT RUN | Runtime unavailable |
| Device FPS/RAM/thermals | NOT RUN | Requires profiling on target phone |

## Test interpretation
Source inspection is not compilation. Unity compile/import is not an APK build. APK creation is not installation/launch. Do not upgrade a result without fresh evidence tied to the exact tested commit.
