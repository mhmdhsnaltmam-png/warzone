#!/data/data/com.termux/files/usr/bin/bash
# WarZone: fix compile error CS0102 in ReticleLibrary (release/merged-test only)
set -e
cd ~/WarZone_Development/GitHubUpload
git fetch origin
git checkout release/merged-test
git pull --ff-only origin release/merged-test
if grep -q "NightId" Assets/Scripts/UI/ReticleLibrary.cs; then echo "تم التصليح من قبل"; exit 0; fi
base64 -d <<'B64' | gunzip | git apply --index
H4sICKDeHGsCA2ZpeGNvbnN0LnBhdGNoAKVTzWrbQBC+6ymmPtnox5ai2C7CkJKTofSQuDS05LCS
VvHCRjIrmdYkOYQ4KeQ9SkihmNAe2jdZvU1nZbmKqO0aKthdzex833w7OxuyKALTPGMZkParNKVZ
2j4OBJvg+nbYPqIZCzh9zXxBxMwKUvB3idJYHNJP0KWhHbmOZTm9vttxfLA7na7raqZp7pZN03V9
x4wHB2DaXeMl6MWMZkzOaTohAYV3RLxPYqrB86+Rf5aL/BryW/lVfpNP+U3DgIb8In/IB/kkHwF3
7/M7+ZDf4nqT38tHFYDWnfypQiCf4waOAvcrn6tQxJ0sw5BzIReAzjka33G9/otB5VU/yFGJu/I0
0MyVFSRxmgGLM3jDzsYZDMB2DRiNqTgnXFk9T9M3BA/DevjS7tX4J1OfswDSjGBFwU8SDsN0hBQ0
bCqiNJtx2oILEDSbinhpw2BQyrm8rDxlFg+uKkX/R4+C1yQYhioFVBUr2QUlYRLzGRxPBMvoh1Pl
4YckGCMaYvpxtWH3T73NaCWyxI4Eo2GJLdwFUrWau2f0QS/m7a1WL8BhwhMB6vzPTl8FX9RblEXQ
PEIZS9nNslYvUM+U89aqZAWnha+BCK+61xW+XtA/IHWiAti0bCcywMZhOX0173Wi1jai8hbWUBUk
+wVJQWo5jqLSt2sahrur0v+lai3ZBl21Wq8rZvUksdt+AzfFniYqBQAA
B64
python3 Tools/ci/source_smoke_check.py | tail -2
git commit -q -m "Fix CS0102: rename Night/Thermal consts in ReticleLibrary

Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>
Claude-Session: https://claude.ai/code/session_016YAXHFVxv94VHiajioE69w"
git push origin release/merged-test
echo "تم. شغّل البناء:"
echo "gh workflow run build-android.yml --repo mhmdhsnaltmam-png/warzone --ref release/merged-test"
