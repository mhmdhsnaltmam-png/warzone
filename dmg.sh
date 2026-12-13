#!/data/data/com.termux/files/usr/bin/bash
# WarZone: lower enemy damage per bullet (6/10/8 -> 2/4/3) (release/merged-test only)
set -e
cd ~/WarZone_Development/GitHubUpload
git fetch origin
git checkout release/merged-test
git pull --ff-only origin release/merged-test
if grep -q "damage = 2f;  interval = .55f" Assets/Scripts/Enemy/EnemyAI.cs; then echo "تم من قبل"; exit 0; fi
base64 -d <<'B64' | gunzip | git apply --index
H4sICD8THmsCA2RtZy5wYXRjaADFlE1vnDAQhu/8ijkmpXh3+VjIokpJkx566CWRWqk3xwyLBWsj
7LBNq/73jtlEAQ7dKIq0ljB+B+udx+MRhSxLCIKttMAXV8agNYs70cmW3l8U7h4P89VXJgzcH9vh
SVXgL8gwDTOOjEUo+AWPYLVcruPYC4LgeBbP9/1XZLq8hCDNPl6AP8wkFd+hablA+MG7n1qhB+NR
NppbqNp8GjZ7aUUFZ6Y+n3744wUwG4IbhIHhrpZNw261riVugFzhE6TLMic/ua0sqTghVeqelnR6
WnfIhZVauQALKWBaChUk1yQKvuNbfBIglcWu5w1pljijPW9qEiGLndODM4mZcxW6x+6z5MZtda73
ZFrnx9m/I6XganNgX0XO7Jk9G7FHM3YWJWP2cMy+cnvH7GH2wh4NeAf2ZDjHhD37D3uBJX9o7GYe
f2JfjtnXI/bVnD0dbuiZPR6zZ/O6R9m47tmo7umcPXlh90/RM+H79Ix/ip6J5+xv6xn/FD0TvU/P
TPD+TuViAddcVAiWnkp38rdWlpKVEpsi0GXQS9yTs5EKQSuBObTYCWwHfMpu6GAdIGV+BHRXyWa/
Rd3faFeEb9xWJbvW5sxV4oMjpPkQvcFteMuL89z7B1FPIDwwBgAA
B64
python3 Tools/ci/source_smoke_check.py | tail -2
git commit -q -m "Balance: lower enemy damage per bullet for easier on-device testing

Co-Authored-By: Claude Sonnet 5.5 <noreply@anthropic.com>
Claude-Session: https://claude.ai/code/session_016YAXHFVxv94VHiajioE69w"
git push origin release/merged-test
echo "تم."
