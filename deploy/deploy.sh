#!/usr/bin/env bash
# Puts the dashboard on a server with Docker, over ssh. Where to is in ~/.house-dashboard/deploy.env (see deploy.env.example).
#   bash deploy/deploy.sh look     lists what would be sent. Doesn't touch the server
#   bash deploy/deploy.sh send     copies it and builds the image. What runs there goes on as it was, and the key is never touched. If it can't be built, nothing is changed
#   bash deploy/deploy.sh start    starts it with the new image, and says so when that didn't work. The first time add-homey.sh does this, when the owner has entered the key
#   bash deploy/deploy.sh back     puts the version before the last "send" back and starts it
# The house and the layout of the real home come from ~/.house-dashboard, outside the project: house.glb and layout.json. The server's own key is in known_hosts there.
# On the server, .env beside docker-compose.yml says who may open the page: ALLOW and HOSTS.
set -euo pipefail
cd "$(dirname "$0")/.."; W=${1:?look, send, start or back}; H="$HOME/.house-dashboard"
for f in deploy.env known_hosts house.glb layout.json; do [ -e "$H/$f" ] || { echo "$H/$f is missing."; exit 1; }; done
. "$H/deploy.env"; D=${FOLDER:?FOLDER is missing in deploy.env}
go(){ ssh -i "${SSH_KEY:?SSH_KEY is missing in deploy.env}" -o "UserKnownHostsFile=\"$H/known_hosts\"" -o StrictHostKeyChecking=yes -o BatchMode=yes "${SERVER:?SERVER is missing in deploy.env}" "$@"; }
T=$(mktemp -d); trap 'rm -rf "$T"' EXIT
mkdir "$T/config"; cp "$H/house.glb" "$H/layout.json" "$T/config/"; cp deploy/docker-compose.yml deploy/add-homey.sh "$T/"
tar --exclude=./bin --exclude=./obj -C server -cf - . | { mkdir "$T/server"; tar -C "$T/server" -xf -; }
# a key must never come along, nor the sign-in of an older Homey (Keys.cs and Account.cs say what these files look like)
secrets=$( { find "$T" -iname 'homeys*'; grep -rliE '"(key|secret|refresh|session)"[[:space:]]*:' "$T" --include='*.json*' || true; } | sort -u)
if [ -n "$secrets" ]; then echo "$secrets"; echo "There is a key or a sign-in in what would be sent. Stopped."; exit 1; fi
case $W in
  look) (cd "$T"; find . -type f -printf '%8s  %p\n' | sort -k2);;
  send)
    tar -C "$T" -cf - . | go "set -e; umask 022; mkdir -p $D; cd $D; rm -rf .new; mkdir .new; tar -C .new --no-same-owner -xf -"
    diff <(cd "$T"; find . -type f | LC_ALL=C sort | tr '\n' '\0' | xargs -0 sha256sum | sed 's/ \*/  /') <(go "cd $D/.new; find . -type f | LC_ALL=C sort | tr '\n' '\0' | xargs -0 sha256sum") || { echo "Not the same on the server. Nothing is changed there."; exit 1; }
    go "cd $D; docker compose --project-directory . -f .new/docker-compose.yml config -q" || { echo "Something is missing in $D/.env on the server. Nothing is changed there."; exit 1; }
    go "cd $D && docker build -q -t house-dashboard:new .new/server" || { echo "It can't be built. Nothing is changed on the server."; exit 1; }
    go "set -e; cd $D; sudo install -d -o 1654 -g 1654 -m 700 key
      rm -rf .before; mkdir .before; for f in server docker-compose.yml add-homey.sh config; do if [ -e \$f ]; then mv \$f .before/; fi; mv .new/\$f .; done; rmdir .new
      if docker image inspect house-dashboard:local >/dev/null 2>&1; then docker tag house-dashboard:local house-dashboard:rollback; fi
      docker tag house-dashboard:new house-dashboard:local; docker rmi house-dashboard:new >/dev/null; docker image ls house-dashboard --format '{{.Repository}}:{{.Tag}} {{.Size}}'";;
  start)
    go "set -e; cd $D; docker compose up -d house-dashboard; sleep ${WAIT:-8}; docker ps --filter name=house-dashboard --format '{{.Names}} {{.Status}}'
      test \"\$(docker inspect -f '{{.State.Status}}' house-dashboard)\" = running" || { echo "It did not start. On the server, in $D: docker compose logs --tail 50 house-dashboard"; exit 1; };;
  back)  go "set -e; cd $D; test -e .before/server; docker image inspect house-dashboard:rollback >/dev/null; for f in server docker-compose.yml add-homey.sh config; do rm -rf \$f; mv .before/\$f .; done; docker tag house-dashboard:rollback house-dashboard:local; docker compose up -d house-dashboard";;
  *) echo "look, send, start or back"; exit 1;;
esac
