# install-remote.ps1 — Build psst-server and install on a remote machine via SSH
#
# Usage:
#   .\install-remote.ps1 -Vault fiora
#   .\install-remote.ps1 -Vault fiora -Arch x64
#   .\install-remote.ps1 -Vault fiora -Arch arm -InstallDir ~/psst-server
#
# The vault must have SSH_IP, SSH_USER, SSH_PASS secrets.

param(
    [Parameter(Mandatory)][string]$Vault,
    [ValidateSet("arm64", "arm", "x64")]
    [string]$Arch = "arm64",
    [string]$InstallDir = "~/psst-server"
)

$rids = @{ "arm64" = "linux-arm64"; "arm" = "linux-arm"; "x64" = "linux-x64" }
$rid  = $rids[$Arch]
$proj = "$PSScriptRoot\..\src\PsstServer.csproj"
$dist = "$PSScriptRoot\..\dist\$rid"
$tar  = "$PSScriptRoot\..\dist\psst-server-$Arch.tar.gz"

# Build
Write-Host "Building psst-server for $rid..." -ForegroundColor Cyan
dotnet publish $proj -r $rid --self-contained true /p:PublishAot=false -c Release -o $dist
if ($LASTEXITCODE -ne 0) { Write-Error "Build failed"; exit 1 }

New-Item -ItemType Directory -Path "$PSScriptRoot\..\dist" -Force | Out-Null
tar -czf $tar -C $dist .
Write-Host "Packaged -> $tar" -ForegroundColor Green

# Upload & install
Write-Host "Deploying to remote ($Vault)..." -ForegroundColor Cyan

$localTar = $tar -replace '\\', '/'

psst $Vault run python -c @"
import paramiko, os

ssh = paramiko.SSHClient()
ssh.set_missing_host_key_policy(paramiko.AutoAddPolicy())
ssh.connect(os.environ['SSH_IP'], username=os.environ['SSH_USER'], password=os.environ['SSH_PASS'])

sftp = ssh.open_sftp()
sftp.put(r'$localTar', '/tmp/psst-server.tar.gz')
sftp.close()
print('Uploaded.')

for cmd in [
    'mkdir -p $InstallDir',
    'tar -xzf /tmp/psst-server.tar.gz -C $InstallDir',
    'chmod +x $InstallDir/psst-server',
    'pkill -f psst-server || true',
    'nohup $InstallDir/psst-server > $InstallDir/psst-server.log 2>&1 &',
    'sleep 1 && curl -s http://localhost:5000/vaults || echo no-response',
]:
    _, out, err = ssh.exec_command(cmd)
    o, e = out.read().decode().strip(), err.read().decode().strip()
    if o: print(o)
    if e: print(e)

ssh.close()
print('Done.')
"@

if ($LASTEXITCODE -ne 0) { Write-Error "Deployment failed." }
