# psst-server

ASP.NET Core minimal API backend for psst. Stores secrets in SQLite, supports vault namespacing.

## Config

Persistent config lives at `~/.psst-server/appsettings.json` (never overwritten by deploys):

```json
{
  "ApiKey": "your-api-key",
  "DbPath": "/home/user/.psst-server/secrets.db",
  "Urls": "http://0.0.0.0:5000"
}
```

## Deploy to fiora (ARM64)

**1. Build**

```powershell
dotnet publish server/src/PsstServer.csproj -r linux-arm64 --self-contained true /p:PublishAot=false -c Release
```

**2. Package**

```powershell
tar -czf server/psst-server-arm64.tar.gz -C server/src/bin/Release/net10.0/linux-arm64/publish .
```

**3. Upload & restart** (uses `fiora` vault for SSH creds)

```powershell
psst fiora run python -c "
import paramiko, os
ssh = paramiko.SSHClient()
ssh.set_missing_host_key_policy(paramiko.AutoAddPolicy())
ssh.connect(os.environ['SSH_IP'], username=os.environ['SSH_USER'], password=os.environ['SSH_PASS'])

sftp = ssh.open_sftp()
sftp.put(r'server/psst-server-arm64.tar.gz', '/tmp/psst-server-arm64.tar.gz')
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

```powershell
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

## Client setup

```powershell
psst proxy enable --rest-url http://<server-ip>:5000 --api-key <key>
psst proxy disable   # toggle off (url/key preserved)
psst proxy enable    # toggle back on
psst proxy status
```
