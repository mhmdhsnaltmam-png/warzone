# Asset Inventory and License Register

Updated: 2026-12-09

## Existing project assets
| Asset/source | Current record | Release decision |
|---|---|---|
| Phase 1 player/enemy rig and animations | Downloaded/staged by CI from project release archive with SHA-256 pin in workflows | Preserve archive provenance and verify redistribution terms before public release |
| Tactical and Yellow Mummy outfits | Included in supplied Phase 1 asset pack | Rights/redistribution terms still require review |
| White Mummy candidate | 100Avatars R1 avatar 036 "Mummy"; source collection declared CC0 1.0 | Exact model bytes/hash and Unity Humanoid import not yet verified; do not claim integrated |
| Pharaoh outfit | No verified redistributable FBX accepted | Blocked; do not use unlicensed replacement |
| Quaternius Universal Animation Library | Candidate source pages identify CC0 assets | Not downloaded/integrated; retargeting still required |
| KayKit Adventurers Character Pack 1.0 | Candidate mirror declares CC0 1.0 | Stylized art; not selected as final military character |
| Military RTS Character candidate | Third-party CC0 label only; official license not verified | Do not import/redistribute |
| Poly Haven | CC0 asset library | Verify individual asset source and retain metadata |
| Kenney assets | Pack-specific licensing | Verify exact pack license and retain archive |

## Existing weapon / environment content
- Preserve existing weapon models, textures, HUD sprites and world assets unless a verified replacement is superior and properly licensed.
- Keep a source URL, creator, license, acquisition date, archive hash and in-project path for each newly imported asset.
- Do not infer license from a search snippet or from the fact an asset is freely downloadable.

## Protected assets
- Assets/Resources/Real/Prop_UAV.bytes and all UAV/drone assets are protected from modification during this work.

## Release blocker
Commercial redistribution cannot be approved until the terms for Phase 1 rig/outfit pack and any third-party weapon/environment assets are confirmed and documented.
