#!/usr/bin/env bash
# Puts a server release live on the droplet. Runs as the deploy user, fed
# over SSH so the droplet always runs this repository's copy:
#
#   scp porchlight-server.tar.gz deploy@HOST:
#   ssh deploy@HOST bash -s -- RELEASE_NAME < deploy/release.sh
#
# The tarball holds porchlight-server and maps/. Each release gets its own
# folder under /opt/porchlight/releases, and /opt/porchlight/current points at
# the live one. If the new server doesn't stay up, current goes back to the
# previous release.

set -euo pipefail

name=${1:?usage: release.sh RELEASE_NAME}
root=/opt/porchlight
dir=$root/releases/$name
tarball=$HOME/porchlight-server.tar.gz
keep=5

rm -rf "$dir"
mkdir -p "$dir"
tar -xzf "$tarball" -C "$dir"
rm -f "$tarball"
chmod 755 "$dir/porchlight-server"

previous=$(readlink -f "$root/current" 2> /dev/null || true)

restarts() { systemctl show porchlight -p NRestarts --value; }

switch_to() {
  ln -sfn "$1" "$root/current.new"
  mv -T "$root/current.new" "$root/current"
  sudo /usr/bin/systemctl restart porchlight
  # Read after the restart, since a manual restart may reset the counter.
  before=$(restarts)
  # Healthy means still running a few seconds later without systemd having
  # had to restart it.
  sleep 5
  systemctl is-active --quiet porchlight && [ "$(restarts)" = "$before" ]
}

if switch_to "$dir"; then
  echo "Release $name is live."
else
  echo "Release $name didn't stay up:" >&2
  journalctl -u porchlight -n 30 --no-pager >&2 || true
  if [ -n "$previous" ] && [ -d "$previous" ] && [ "$previous" != "$dir" ]; then
    echo "Rolling back to $(basename "$previous")." >&2
    switch_to "$previous" || echo "The previous release didn't come up either." >&2
  fi
  exit 1
fi

# Keep the newest few releases for rolling back by hand.
ls -1dt "$root"/releases/*/ | tail -n +$((keep + 1)) | while read -r old; do
  [ "$(readlink -f "$old")" = "$(readlink -f "$root/current")" ] || rm -rf "$old"
done
