#!/bin/bash
# install-remote.sh — Build psst-server and install on a remote machine via SSH
#
# Usage:
#   ./install-remote.sh <vault> [arch] [install_dir]
#
#   vault       — psst vault name with SSH_IP, SSH_USER, SSH_PASS secrets
#   arch        — arm64 (default), arm, x64
#   install_dir — remote install path (default: ~/psst-server)
#
# Example:
#   ./install-remote.sh fiora arm64
#   ./install-remote.sh fiora x64 ~/psst-server

set -e

VAULT="${1:?Usage: $0 <vault> [arch] [install_dir]}"
ARCH="${2:-arm64}"
INSTALL_DIR="${3:-~/psst-server}"

case "$ARCH" in
    arm64) RID="linux-arm64" ;;
    arm)   RID="linux-arm"   ;;
    x64)   RID="linux-x64"   ;;
    *)     echo "Unknown arch: $ARCH (use arm64, arm, x64)"; exit 1 ;;
esac

PROJ="$(dirname "$0")/../src/PsstServer.csproj"
DIST="$(dirname "$0")/../dist/$RID"
TAR="$(dirname "$0")/../dist/psst-server-$ARCH.tar.gz"

# Build
echo "Building psst-server for $RID..."
dotnet publish "$PROJ" -r "$RID" --self-contained true /p:PublishAot=false -c Release -o "$DIST"
mkdir -p "$(dirname "$TAR")"
tar -czf "$TAR" -C "$DIST" .
echo "Packaged -> $TAR"

# Upload & install via psst + paramiko
echo "Deploying to remote ($VAULT)..."

psst "$VAULT" run python3 -c "
import paramiko, os

ssh = paramiko.SSHClient()
ssh.set_missing_host_key_policy(paramiko.AutoAddPolicy())
ssh.connect(os.environ['SSH_IP'], username=os.environ['SSH_USER'], password=os.environ['SSH_PASS'])

sftp = ssh.open_sftp()
sftp.put('$TAR', '/tmp/psst-server.tar.gz')
sftp.close()
print('Uploaded.')

for cmd in [
    'mkdir -p $INSTALL_DIR',
    'tar -xzf /tmp/psst-server.tar.gz -C $INSTALL_DIR',
    'chmod +x $INSTALL_DIR/psst-server',
    'pkill -f psst-server || true',
    'nohup $INSTALL_DIR/psst-server > $INSTALL_DIR/psst-server.log 2>&1 &',
    'sleep 1 && curl -s http://localhost:5000/vaults || echo no-response',
]:
    _, out, err = ssh.exec_command(cmd)
    o, e = out.read().decode().strip(), err.read().decode().strip()
    if o: print(o)
    if e: print(e)

ssh.close()
print('Done.')
"

echo "Deployed psst-server to $INSTALL_DIR on remote."
