#!/usr/bin/env bash
# Sets up a fresh Ubuntu 24.04 droplet to run the Porchlight server.
# Safe to run again: it only fills in what's missing, and never touches the
# database or an existing environment file.
#
# Run as root from your PC, in the repository root:
#
#   scp -r deploy root@DROPLET_IP:/root/
#   ssh root@DROPLET_IP "bash /root/deploy/bootstrap.sh play.example.com 'ssh-ed25519 AAAA... porchlight-deploy'"
#
# Arguments:
#   1. The domain players connect to. Its A record must already point at the
#      droplet, so Caddy can get a TLS certificate.
#   2. The public key GitHub Actions deploys with (deploy/README.md says how
#      to make it).
#
# See "Hosting and deployment" in docs/architecture.md.

set -euo pipefail

domain=${1:?usage: bootstrap.sh DOMAIN DEPLOY_PUBLIC_KEY}
deploy_key=${2:?usage: bootstrap.sh DOMAIN DEPLOY_PUBLIC_KEY}
here=$(cd "$(dirname "$0")" && pwd)

if [ "$(id -u)" -ne 0 ]; then
  echo "Run as root." >&2
  exit 1
fi

echo "== Packages"
export DEBIAN_FRONTEND=noninteractive
apt-get update -qq
apt-get upgrade -y -qq
apt-get install -y -qq curl gnupg debian-keyring debian-archive-keyring apt-transport-https unattended-upgrades sqlite3 > /dev/null

# Caddy from its own apt repository, as caddyserver.com/docs/install describes.
if ! command -v caddy > /dev/null; then
  curl -1sLf https://dl.cloudsmith.io/public/caddy/stable/gpg.key \
    | gpg --dearmor -o /usr/share/keyrings/caddy-stable-archive-keyring.gpg
  curl -1sLf https://dl.cloudsmith.io/public/caddy/stable/debian.deb.txt \
    > /etc/apt/sources.list.d/caddy-stable.list
  chmod o+r /usr/share/keyrings/caddy-stable-archive-keyring.gpg /etc/apt/sources.list.d/caddy-stable.list
  apt-get update -qq
  apt-get install -y -qq caddy > /dev/null
fi

echo "== Users"
# porchlight runs the server and owns the database. It can't change the
# server's own files.
if ! id porchlight > /dev/null 2>&1; then
  useradd --system --home-dir /var/lib/porchlight --create-home --shell /usr/sbin/nologin porchlight
fi
# deploy is the account GitHub Actions signs in as. It owns the releases and
# may restart the service, nothing more.
if ! id deploy > /dev/null 2>&1; then
  useradd --create-home --shell /bin/bash deploy
fi
# So a failed release can print the server's log.
usermod -aG systemd-journal deploy
install -d -m 700 -o deploy -g deploy /home/deploy/.ssh
touch /home/deploy/.ssh/authorized_keys
grep -qxF "$deploy_key" /home/deploy/.ssh/authorized_keys || echo "$deploy_key" >> /home/deploy/.ssh/authorized_keys
chown deploy:deploy /home/deploy/.ssh/authorized_keys
chmod 600 /home/deploy/.ssh/authorized_keys

cat > /etc/sudoers.d/porchlight-deploy <<'EOF'
deploy ALL=(root) NOPASSWD: /usr/bin/systemctl restart porchlight
EOF
chmod 440 /etc/sudoers.d/porchlight-deploy
visudo -cf /etc/sudoers.d/porchlight-deploy > /dev/null

echo "== Folders"
install -d -m 755 -o deploy -g deploy /opt/porchlight /opt/porchlight/releases
install -d -m 750 -o porchlight -g porchlight /var/lib/porchlight
install -d -m 750 -o root -g porchlight /etc/porchlight

# Secrets and server flags. Written once; edit it on the droplet afterwards.
if [ ! -f /etc/porchlight/env ]; then
  install -m 640 -o root -g porchlight "$here/porchlight.env.example" /etc/porchlight/env
  echo "Wrote /etc/porchlight/env. Put the Steam Web API key in it."
fi

echo "== Service"
install -m 644 "$here/porchlight.service" /etc/systemd/system/porchlight.service
systemctl daemon-reload
# Enabled now, started by the first deploy (there's no server binary yet).
systemctl enable porchlight > /dev/null

echo "== Caddy"
sed "s/{DOMAIN}/$domain/" "$here/Caddyfile" > /etc/caddy/Caddyfile
caddy validate --config /etc/caddy/Caddyfile --adapter caddyfile > /dev/null
systemctl reload-or-restart caddy

echo "== Firewall"
# The DigitalOcean Cloud Firewall should allow the same ports; this covers
# the droplet if it's ever left out of it.
ufw allow OpenSSH > /dev/null
ufw allow 80/tcp > /dev/null
ufw allow 443/tcp > /dev/null
ufw --force enable > /dev/null

echo
echo "Done. Next:"
echo "  1. Edit /etc/porchlight/env (Steam Web API key, server flags)."
echo "  2. Run the Nightly workflow, or deploy by hand (deploy/README.md)."
echo "  3. Check it: systemctl status porchlight; journalctl -u porchlight -f"
