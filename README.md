# psst-server

ASP.NET Core minimal API backend built for [psst](https://github.com/nhuduann/psst) — the forked and extended version, not the original by Michael Livshits.

Designed for AOT compilation (`PublishAot=true` in the csproj). When cross-compiling to ARM64 from Windows, AOT must be disabled (`/p:PublishAot=false`) — the binary is still self-contained and fast, just not native AOT.

> **If something goes wrong** — check `~/psst-server/psst-server.log` on the server first. Common issues: server not listening on `0.0.0.0` (check `Urls` in config), wrong API key (check `ApiKey` in config), process not running (`pkill -f psst-server` then restart).

## License

MIT — see [LICENSE](LICENSE).

---

## Config

Persistent config lives at `~/.psst-server/appsettings.json` (never overwritten by deploys):

```json
{
  "ApiKey": "your-api-key",
  "DbPath": "/home/user/.psst-server/secrets.db",
  "Urls": "http://0.0.0.0:5000"
}
```

---

## Build & Deploy

### Targets

| Target                | Runtime ID    | Notes                                        |
| --------------------- | ------------- | -------------------------------------------- |
| Raspberry Pi (32-bit) | `linux-arm`   | Pi 2/3/4 running 32-bit OS                   |
| Raspberry Pi (64-bit) | `linux-arm64` | Pi 3/4/5 running 64-bit OS, any ARM64 server |
| x64 Linux             | `linux-x64`   | Standard servers                             |

AOT is disabled for cross-compilation from Windows (`/p:PublishAot=false`). The output is still a self-contained single binary — no .NET runtime needed on the target.

**1. Build** using the provided scripts (output goes to `dist/`):

```
# Windows
.\scripts\build.ps1 -Target pi      # Pi 64-bit (arm64)
.\scripts\build.ps1 -Target pi32    # Pi 32-bit (arm32)
.\scripts\build.ps1 -Target linux   # x64 Linux
.\scripts\build.ps1 -Target all     # all targets

# Linux / macOS
./scripts/build.sh pi
./scripts/build.sh all
```

Or manually (replace `linux-arm64` with your target RID):

```
dotnet publish src/PsstServer.csproj -r linux-arm64 --self-contained true /p:PublishAot=false -c Release
tar -czf psst-server-arm64.tar.gz -C src/bin/Release/net10.0/linux-arm64/publish .
```

**3. Upload & restart** (example using psst + paramiko to deploy via SSH — uses a vault for credentials)

```
psst <your-vault> run python -c "
import paramiko, os
ssh = paramiko.SSHClient()
ssh.set_missing_host_key_policy(paramiko.AutoAddPolicy())
ssh.connect(os.environ['SSH_IP'], username=os.environ['SSH_USER'], password=os.environ['SSH_PASS'])

sftp = ssh.open_sftp()
sftp.put(r'psst-server-arm64.tar.gz', '/tmp/psst-server-arm64.tar.gz')
sftp.close()

for cmd in [
    'mkdir -p ~/psst-server',
    'tar -xzf /tmp/psst-server-arm64.tar.gz -C ~/psst-server',
    'chmod +x ~/psst-server/psst-server',
    'pkill -f psst-server || true',
    'nohup ~/psst-server/psst-server > ~/psst-server/psst-server.log 2>&1 &',
]:
    _, out, err = ssh.exec_command(cmd)
    print(out.read().decode(), err.read().decode())

ssh.close()
"
```

Or copy manually and run directly on the Pi:

```
scp psst-server-arm64.tar.gz pi@raspberrypi:~/
ssh pi@raspberrypi
mkdir -p ~/psst-server
tar -xzf psst-server-arm64.tar.gz -C ~/psst-server
chmod +x ~/psst-server/psst-server
nohup ~/psst-server/psst-server > ~/psst-server/psst-server.log 2>&1 &
```

**4. Verify**

```
curl -s http://<pi-ip>:5000/vaults -H "X-Api-Key: your-api-key"
```

---

## Client setup

Requires the [psst](https://github.com/duanddqn/psst) client (the forked version — proxy support is not in the original).

```
psst proxy enable --rest-url http://<server-ip>:5000 --api-key <key>
psst proxy disable   # toggle off (url/key preserved)
psst proxy enable    # toggle back on
psst proxy status
```

If the server goes down, disable proxy to fall back to local vaults — your URL and key stay saved:

```
psst proxy disable
psst proxy enable    # re-enable when server is back
```

Hall of Shame
