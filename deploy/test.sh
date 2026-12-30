#!/usr/bin/env bash
# Tries deploy.sh without a server: bash deploy/test.sh. Everything happens in a folder of its own that is removed afterwards.
# "ssh" only runs the command here, and "docker" and "sudo" are stand-ins that write down what they were asked. So this says nothing about Docker itself.
set -uo pipefail
cd "$(dirname "$0")/.."
X=$(mktemp -d); trap 'rm -rf "$X"' EXIT
mkdir -p "$X/bin" "$X/home/.house-dashboard" "$X/there" "$X/images"; export X HOME="$X/home" PATH="$X/bin:$PATH" WAIT=0 FAIL=
H="$HOME/.house-dashboard"
printf 'SERVER=x\nSSH_KEY=x\nFOLDER=%s\n' "$X/there" > "$H/deploy.env"; : > "$H/known_hosts"; echo house-1 > "$H/house.glb"; echo '{"zones":{}}' > "$H/layout.json"

cat > "$X/bin/ssh" <<'S'
#!/usr/bin/env bash
set -o pipefail; bash -c "${!#}" | sed 's/^\([0-9a-f]\{64\}\) \*/\1  /'     # as Linux writes it: Git Bash puts a * before the name
S
cat > "$X/bin/sudo" <<'S'
#!/usr/bin/env bash
mkdir -p key
S
cat > "$X/bin/docker" <<'S'
#!/usr/bin/env bash
I="$X/images"; echo "docker $*" >> "$X/asked"
name(){ echo "$I/${1##*:}"; }
case "$1 ${2:-}" in
  "build -q")       [ "$FAIL" != build ] || exit 1; echo "$RANDOM$RANDOM" > "$I/new";;
  "image inspect")  [ -e "$(name "$3")" ];;
  "tag "*)          cp "$(name "$2")" "$(name "$3")";;
  "rmi "*)          rm "$(name "$2")";;
  "compose up")     [ "$FAIL" != up ];;
  "inspect -f")     if [ "$FAIL" = crash ]; then echo restarting; else echo running; fi;;
  "ps "*)           echo "house-dashboard Up 3 hours";;
esac
S
chmod +x "$X/bin/"*

good=0 bad=0
ok(){ if eval "$2"; then good=$((good+1)); else bad=$((bad+1)); echo "NOT OK  $1"; fi; }
run(){ out=$(bash deploy/deploy.sh "$@" 2>&1); code=$?; }
there="$X/there"

run look;                     ok "look: nothing on the server" '[ $code = 0 ] && [ -z "$(ls -A "$there")" ]'
run send;                     ok "send: everything is there" '[ $code = 0 ] && [ "$(cat "$there/config/house.glb")" = house-1 ] && [ -e "$there/server/Program.cs" ] && [ -e "$X/images/local" ] && [ ! -e "$X/images/new" ] && [ ! -e "$there/.new" ]'
run start;                    ok "start" '[ $code = 0 ]'
FAIL=up run start;            ok "a start that fails is not called a success" '[ $code != 0 ] && [[ $out == *"did not start"* ]]'
FAIL=crash run start;         ok "nor one that stops again at once" '[ $code != 0 ] && [[ $out == *"did not start"* ]]'

first=$(cat "$X/images/local"); echo house-2 > "$H/house.glb"
FAIL=build run send;          ok "what can't be built changes nothing" '[ $code != 0 ] && [[ $out == *"Nothing is changed"* ]] && [ "$(cat "$there/config/house.glb")" = house-1 ] && [ "$(cat "$X/images/local")" = "$first" ] && [ ! -e "$there/.before/server" ]'
run send;                     ok "the next one" '[ $code = 0 ] && [ "$(cat "$there/config/house.glb")" = house-2 ] && [ "$(cat "$there/.before/config/house.glb")" = house-1 ] && [ "$(cat "$X/images/rollback")" = "$first" ]'
run back;                     ok "back: files and image" '[ $code = 0 ] && [ "$(cat "$there/config/house.glb")" = house-1 ] && [ "$(cat "$X/images/local")" = "$first" ]'

# secrets, also those of an older Homey
for secret in '[{"name":"A","key":"x"}]' '[{"name":"A","account":{"client":"c","secret":"s","refresh":"r"}}]'; do
  echo "$secret" > "$H/layout.json"; before=$(ls -lA "$there"); run send
  ok "stopped: $secret" '[ $code != 0 ] && [[ $out == *Stopped* ]] && [ "$(ls -lA "$there")" = "$before" ]'
done
echo "$good fine, $bad not"; [ "$bad" = 0 ]
