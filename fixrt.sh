#!/data/data/com.termux/files/usr/bin/bash
# WarZone: fix compile error CS7036 in GameUI reticle button (release/merged-test only)
set -e
cd ~/WarZone_Development/GitHubUpload
git fetch origin
git checkout release/merged-test
git pull --ff-only origin release/merged-test
if grep -q 'reticleBtn", safe, TopRightAnchor, TopRightAnchor' Assets/Scripts/UI/GameUI.cs; then echo "تم التصليح من قبل"; exit 0; fi
base64 -d <<'B64' | gunzip | git apply --index
H4sICNLtHGsCA2ZpeHJ0LnBhdGNoAKVRUWvCMBB+7684fGrXpDbV1oEI6gZD9tbNDfYW08QGalLS
6Mb255eqxTmYg+0guST33X3fXQopBGC8lhZof9Y03Db9B2Zk7fxy0b+jG75cRKyB1aWoJ1XB3yBh
13yU0ShapVlBBgMgcZwNhx7G+HJ1LwzDXximU8CEJAM0gvDo3ZNy8aamjMMzNS9acQ8622lZwHwr
qyLnVrKKz7fWauUHJ8jH6diaqDS10Mh3DhNIMwFXcD/28FfIjhow1oVz6/fMsa5VPQQNFRzBo65z
uS7tTLFSG3fPa58MRzGCNAkQKP4KT5xZbRK/5UF7tiAYe+G/WP7Ketb+flaHId3y2pa+sQdkt1uz
5d+TWqmlbLUuNut9Rst2oyttfCIQdCuKiXBSmDSul59LbdyfTc4ER2mbnQqH/gTGSZ+qrAIAAA==
B64
python3 Tools/ci/source_smoke_check.py | tail -2
git commit -q -m "Fix CS7036: reticle button Rt() call missing anchor argument

Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>
Claude-Session: https://claude.ai/code/session_016YAXHFVxv94VHiajioE69w"
git push origin release/merged-test
echo "تم. شغّل البناء:"
echo "gh workflow run build-android.yml --repo mhmdhsnaltmam-png/warzone --ref release/merged-test"
