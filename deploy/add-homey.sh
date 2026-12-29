#!/usr/bin/env bash
# On the server: asks for a Homey and its key, tries it, saves it in key/homeys.json, and starts the dashboard with it.
# The key is typed by its owner. It isn't shown, isn't in any command line or log, and a key that may do more than the dashboard needs is only saved when they say yes.
set -euo pipefail
cd "$(dirname "$0")"
read -rp  "What is this Homey called, such as Office? " name
read -rp  "Its address on the home network, such as 192.0.2.10? " address
read -rsp "The key (nothing is shown while you paste it, then press Enter): " key; echo; echo
# the program asks the same three questions; its own words for them are left out here
try() { printf '%s\n' "$name" "$address" "$key" "$@" | ${ADD:-docker compose run --rm -T add} | sed 's/^What is this Homey called.*then press Enter): //'; }
code=0; try || code=$?
if [ "$code" = 3 ]; then     # it may do more than the dashboard needs: that is for its owner to say
  read -rp "Save it anyway (y/n)? " yes; echo
  case "$yes" in [yY]*) try y;; *) echo "Nothing saved."; exit 1;; esac
elif [ "$code" != 0 ]; then exit "$code"; fi
${START:-docker compose up -d --force-recreate house-dashboard}
echo; echo "Done. Open http://<this server>:8092 on the home network."
