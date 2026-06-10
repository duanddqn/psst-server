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

## Deploy to fiora (ARM64)

**1. Build**

```
dotnet publish src/PsstServer.csproj -r linux-arm64 --self-contained true /p:PublishAot=false -c Release
```

**2. Package**

```
tar -czf psst-server-arm64.tar.gz -C src/bin/Release/net10.0/linux-arm64/publish .
```

**3. Upload & restart** (uses `fiora` vault for SSH creds)

```
psst fiora run python -c "
import paramiko, os
ssh = paramiko.SSHClient()
ssh.set_missing_host_key_policy(paramiko.AutoAddPolicy())
ssh.connect(os.environ['SSH_IP'], username=os.environ['SSH_USER'], password=os.environ['SSH_PASS'])

sftp = ssh.open_sftp()
sftp.put(r'psst-server-arm64.tar.gz', '/tmp/psst-server-arm64.tar.gz')
sftp.close()

for cmd in [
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

**4. Verify**

```
psst fiora run python -c "
import paramiko, os
ssh = paramiko.SSHClient()
ssh.set_missing_host_key_policy(paramiko.AutoAddPolicy())
ssh.connect(os.environ['SSH_IP'], username=os.environ['SSH_USER'], password=os.environ['SSH_PASS'])
_, out, _ = ssh.exec_command('curl -s http://localhost:5000/vaults -H \"X-Api-Key: \$PSST_API_KEY\"')
print(out.read().decode())
ssh.close()
"
```

---

## Client setup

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
