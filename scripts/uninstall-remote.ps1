# uninstall-remote.ps1 — Stop and remove psst-server from a remote machine via SSH
#
# NOTE: Only the install directory is removed. Data and config are left intact at:
#   ~/.psst-server/appsettings.json   — server config (ApiKey, DbPath, Urls)
#   ~/.psst-server/secrets.db         — secrets database
# To fully wipe, delete ~/.psst-server/ manually on the remote.
#
# Usage:
#   .\uninstall-remote.ps1 -Vault fiora
#   .\uninstall-remote.ps1 -Vault fiora -InstallDir ~/psst-server

param(
    [Parameter(Mandatory)][string]$Vault,
    [string]$InstallDir = "~/psst-server"
)

Write-Host "Uninstalling psst-server from remote ($Vault)..." -ForegroundColor Cyan

psst $Vault run python -c @"
import paramiko, os

ssh = paramiko.SSHClient()
ssh.set_missing_host_key_policy(paramiko.AutoAddPolicy())
ssh.connect(os.environ['SSH_IP'], username=os.environ['SSH_USER'], password=os.environ['SSH_PASS'])

for cmd in [
    'pkill -f psst-server || true',
    'rm -rf $InstallDir',
    'echo removed',
]:
    _, out, err = ssh.exec_command(cmd)
    o, e = out.read().decode().strip(), err.read().decode().strip()
    if o: print(o)
    if e: print(e)

ssh.close()
"@

if ($LASTEXITCODE -eq 0) {
    Write-Host "psst-server removed from $InstallDir on remote." -ForegroundColor Green
    Write-Host "Data and config preserved at ~/.psst-server/ on remote." -ForegroundColor DarkYellow
    Write-Host "To fully wipe, run: ssh <host> 'rm -rf ~/.psst-server'" -ForegroundColor DarkYellow
} else {
    Write-Error "Uninstall failed."
}
