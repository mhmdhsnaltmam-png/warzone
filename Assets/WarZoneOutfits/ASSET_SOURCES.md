# Character asset sources and licenses

## White mummy character
- Source identified for a possible future import as `WhiteMummyOutfit_Humanoid.fbx`; it is not downloaded or staged by CI until the exact file SHA-256 is pinned and verified.
- Source collection: Polygonal Mind, 100Avatars R1, avatar 036 "Mummy".
- Collection license: CC0 1.0, as declared by the Open Source Avatars registry.
- Registry: https://github.com/ToxSam/open-source-avatars
- Collection metadata: https://raw.githubusercontent.com/ToxSam/open-source-avatars/main/data/projects.json
- Avatar metadata: https://raw.githubusercontent.com/ToxSam/open-source-avatars/main/data/avatars/100avatars-r1.json
- Immutable model file: https://arweave.net/Re1HKoY5wNgmPC6L1--3PCsqWEZqMPFVpQ1stPqN4B4
- The collection is declared CC0 1.0, but the exact immutable file bytes have not yet been independently hashed in this repository. CI therefore does not download this model. Before import, pin and verify its SHA-256, then pass Unity Humanoid import validation. If its Avatar is invalid, the importer must leave the outfit unavailable rather than fabricate a skeleton.

## Existing outfits
- `TacticalOutfit_Humanoid.fbx` and `YellowMummyOutfit_Humanoid.fbx` are supplied by the project's existing Phase 1 outfit asset pack.
- Their redistribution/license terms must be retained with that pack and checked before public release.

## Pharaoh outfit
- No verified redistributable Pharaoh FBX has been accepted yet.
- A GitHub result containing a Pharaoh FBX was inspected, but its repository did not state an asset license; it is deliberately not used.
- Do not substitute an unlicensed asset or claim that a tinted base soldier is a completed Pharaoh outfit.

## Additional public asset research (not yet imported)

### Quaternius Universal Animation Library
- Official pack: https://quaternius.com/packs/universalanimationlibrary.html
- Quaternius Universal Animation Library 2: https://quaternius.com/packs/universalanimationlibrary2.html
- Public projects document these packs as CC0 1.0 and use them as humanoid animation sources.
- Candidate only: rig compatibility/retargeting against the project's Phase 1 Humanoid Avatar must be checked in Unity before use. No animation files are claimed to be downloaded or integrated.

### KayKit Adventurers Character Pack 1.0
- Public GitHub mirror: https://github.com/KayKit-Game-Assets/KayKit-Character-Pack-Adventures-1.0
- README and LICENSE.txt were inspected; the pack declares CC0 1.0 Universal and describes four rigged/animated stylized characters with 75 clips.
- The art style is stylized fantasy rather than realistic modern military. Kept as an optional test/animation reference, not selected as the final PUBG-style soldier replacement.

### Military RTS Character candidates
- Candidate page: https://sketchfab.com/3d-models/military-rts-character-1-cc0-908065a7006443b29edca30276750a6d
- A third-party GitHub list labels it CC0, but the official model license and downloadable rig were not independently verified here. Not imported and not approved for redistribution.
- Do not rely on third-party lists as a substitute for the model page's actual license and source files.

### Environment / materials
- Poly Haven: https://polyhaven.com/ (CC0 asset library; acquire only named assets and retain source metadata).
- Kenney: https://kenney.nl/assets (individual asset packs declare their own license; verify each pack page and archive license before import).
- No environment pack is considered integrated merely because its source was identified.
