# Deploying the server

The Porchlight server runs on a DigitalOcean droplet (Ubuntu 24.04). Caddy sits in front of it for HTTPS, and the Nightly workflow deploys each new build. See *Hosting and deployment* in [docs/architecture.md](../docs/architecture.md).

| File | What it does |
| --- | --- |
| `bootstrap.sh` | Sets up a fresh droplet once. Safe to run again. |
| `release.sh` | Puts a release live and rolls back if it doesn't stay up. The Nightly workflow runs it over SSH. |
| `porchlight.service` | The systemd service. |
| `Caddyfile` | HTTPS in front of the server, for `wss://DOMAIN/ws`. |
| `porchlight.env.example` | Template for `/etc/porchlight/env`: the Steam Web API key and extra server flags. |

## On the droplet

| Path | What it is |
| --- | --- |
| `/opt/porchlight/releases/<name>/` | One folder per release: `porchlight-server` and `maps/`. The newest five are kept. |
| `/opt/porchlight/current` | Link to the live release. |
| `/var/lib/porchlight/porchlight.db` | The database. Deploys never touch it. |
| `/etc/porchlight/env` | Secrets and flags. Edit it here, then `systemctl restart porchlight`. |

Users: `porchlight` runs the server and owns the database. `deploy` is the account GitHub Actions signs in as; it owns the releases and can only restart the service.

## First-time setup

1. **DNS.** Point a domain's A record (and AAAA, if the droplet has IPv6) at the droplet, for example `play.example.com`. Without a domain, `<ip-with-dashes>.sslip.io` (such as `203-0-113-7.sslip.io`) resolves to the IP and works for testing. Release builds of the client connect to `wss://DOMAIN/ws`, the default of `publicServerUrl` in `client/Assets/Porchlight/Scripts/GameBootstrap.cs`; change it there when the domain changes.
2. **Firewall.** In DigitalOcean, add the droplet to a Cloud Firewall that allows inbound TCP 22, 80 and 443 only. Port 7777 stays closed.
3. **Deploy key.** On your PC, make a key used only by GitHub Actions:
   ```powershell
   ssh-keygen -t ed25519 -N '""' -C "porchlight-deploy" -f $HOME\.ssh\porchlight_deploy
   ```
4. **Bootstrap.** From the repository root, copy this folder up and run the script with the domain and the deploy key's public half:
   ```powershell
   scp -r deploy root@DROPLET_IP:/root/
   ```
   ```powershell
   ssh root@DROPLET_IP "bash /root/deploy/bootstrap.sh play.example.com '$(Get-Content $HOME\.ssh\porchlight_deploy.pub)'"
   ```
5. **Steam key.** On the droplet, put the Steamworks publisher Web API key in `/etc/porchlight/env`. Development sign-in is off, so nobody can sign in without it.
6. **GitHub.** Under Settings > Secrets and variables > Actions:
   - Variable `DEPLOY_HOST`: the domain or IP.
   - Secret `DEPLOY_SSH_KEY`: the contents of `$HOME\.ssh\porchlight_deploy` (the private key).
   - Secret `DEPLOY_KNOWN_HOSTS`: the droplet's host key, from `ssh-keyscan -t ed25519 DEPLOY_HOST` (the same name or IP as the variable, since the entry is keyed by it). Check it matches the droplet before saving it, for example against `ssh-keygen -lf /etc/ssh/ssh_host_ed25519_key.pub` run in the droplet's web console.
7. **First deploy.** Run the Nightly workflow from the Actions tab. Then on the droplet: `systemctl status porchlight` and `journalctl -u porchlight -f`.

## Deploying by hand

From `server/` on your PC:

```powershell
$env:GOOS="linux"; $env:GOARCH="amd64"; $env:CGO_ENABLED="0"; go build -trimpath -o ..\build\server\porchlight-server ./cmd/neighborhood; Remove-Item Env:GOOS, Env:GOARCH, Env:CGO_ENABLED
```

Then from the repository root:

```powershell
Copy-Item -Recurse -Force maps build\server\; tar -czf build\porchlight-server.tar.gz -C build\server porchlight-server maps
```
```powershell
scp -i $HOME\.ssh\porchlight_deploy build\porchlight-server.tar.gz deploy@DROPLET_IP:
```
```powershell
cmd /c "ssh -i %USERPROFILE%\.ssh\porchlight_deploy deploy@DROPLET_IP bash -s -- manual-$(Get-Date -Format yyyyMMdd-HHmm) < deploy\release.sh"
```

## Rolling back

On the droplet, as root, point `current` at an older release and restart:

```bash
ls -t /opt/porchlight/releases
ln -sfn /opt/porchlight/releases/OLDER_RELEASE /opt/porchlight/current
systemctl restart porchlight
```

A release can change the database schema with a migration, and an older server may not read a newer schema. Roll back only to a release with the same migrations, or restore the database too.
