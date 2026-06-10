#!/bin/bash
# uninstall-remote.sh — Stop and remove psst-server from a remote machine via SSH
#
# Usage:
#   ./uninstall-remote.sh <vault> [install_dir]
#
# Example:
#   ./uninstall-remote.sh fiora
#   ./uninstall-remote.sh fiora ~/psst-server

set -e

VAULT="${1:?Usage: $0 <vault> [install_dir]}"
INSTALL_DIR="${2:-~/psst-server}"

echo "Uninstalling psst-server from remote ($VAULT)..."

psst "$VAULT" run python3 -c "
import paramiko, os

ssh = paramiko.SSHClient()
ssh.set_missing_host_key_policy(paramiko.AutoAddPolicy())
ssh.connect(os.environ['SSH_IP'], username=os.environ['SSH_USER'], password=os.environ['SSH_PASS'])

for cmd in [
    'pkill -f psst-server || true',
    'rm -rf $INSTALL_DIR',
    'echo removed',
]:
    _, out, err = ssh.exec_command(cmd)
    o, e = out.read().decode().strip(), err.read().decode().strip()
    if o: print(o)
    if e: print(e)

ssh.close()
"

echo "psst-server removed from $INSTALL_DIR on remote."
