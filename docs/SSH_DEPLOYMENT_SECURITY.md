# SSH Deployment Security — LUMOS

## Deployment key model

LUMOS uses a dedicated SSH deploy key with the **minimum permissions needed to activate a release**. The key grants access only to the `lumos-deploy` account, which can run only one privileged command.

```
GitHub Actions → SSH as lumos-deploy → sudo deploy-helper.sh → activates release
```

## Key generation (done by bootstrap.sh)

```bash
# ed25519 key pair generated on the VPS; private key displayed once and deleted
ssh-keygen -t ed25519 -f ~/.ssh/deploy_key -N "" -C "lumos-deploy@hostname"
cat ~/.ssh/deploy_key.pub >> ~/.ssh/authorized_keys
cat ~/.ssh/deploy_key        # displayed once; save to GitHub secret immediately
rm ~/.ssh/deploy_key         # private key deleted from server
```

The public key is installed in `/home/lumos-deploy/.ssh/authorized_keys`. The private key **lives only in the GitHub Actions `VPS_SSH_PRIVATE_KEY` secret**.

## Sudoers rule (narrow scope)

```
lumos-deploy ALL=(root) NOPASSWD: /opt/lumos/deploy-helper.sh
```

This is the **only** command `lumos-deploy` can run as root. It cannot:
- Open a shell
- Modify firewall rules
- Restart arbitrary services
- Read /etc/lumos credentials

Installed at `/etc/sudoers.d/lumos-deploy`, mode `0440`.

## SSH hardening on VPS (manual configuration)

The following `/etc/ssh/sshd_config` settings are recommended:

```
PasswordAuthentication no
PermitRootLogin prohibit-password
AllowUsers lumos-deploy root
MaxAuthTries 3
LoginGraceTime 30s
ClientAliveInterval 60
ClientAliveCountMax 3
```

After configuring deploy key access, disable root password login.

## StrictHostKeyChecking

The workflow uses `-o StrictHostKeyChecking=yes` and reads the VPS host key from the `VPS_SSH_KNOWN_HOSTS` secret. This prevents MITM attacks during deployment.

Generating the initial known-hosts entry (run from bootstrap.sh output):

```bash
ssh-keyscan -H 207.180.224.129
```

Paste the output into the `VPS_SSH_KNOWN_HOSTS` GitHub Actions secret.

## Key rotation procedure

If the deploy key is compromised or needs rotation:

```bash
# On VPS as root
SSH_DIR=/home/lumos-deploy/.ssh
# Generate a new key pair
ssh-keygen -t ed25519 -f $SSH_DIR/new_deploy_key -N "" -C "lumos-deploy@hostname-rotated"
# Replace authorized_keys atomically
cp $SSH_DIR/new_deploy_key.pub $SSH_DIR/authorized_keys
chmod 600 $SSH_DIR/authorized_keys
# Display new private key; save to GitHub secret
cat $SSH_DIR/new_deploy_key
# Delete from server
rm $SSH_DIR/new_deploy_key
```

Then update `VPS_SSH_PRIVATE_KEY` in GitHub Actions with the new private key.

## SSH port

The VPS SSH port is configured in the `VPS_SSH_PORT` GitHub Actions variable. The default is 22. Changing it to a non-standard port adds obscurity but is not a security requirement. If changed, update the variable and ensure the firewall allows the new port.

## Threat model

| Threat | Mitigated by |
|---|---|
| Stolen deploy key | Narrow sudoers rule; can only run deploy-helper.sh |
| SSH MITM during deployment | StrictHostKeyChecking=yes; known hosts pinned in secret |
| Brute-force SSH | PasswordAuthentication no |
| Leaked VPS_SSH_PRIVATE_KEY | Rotate using the procedure above |
| Rogue tag deploying malicious binary | Build job validates tag is on main; test suite must pass |
| Concurrent deployments corrupting state | flock(1) in deploy-helper.sh; `cancel-in-progress: false` |

## What the deploy key CANNOT do

- Read `/etc/lumos/cloud.env` or any other credential file
- Create or modify firewall rules
- Change Nginx configuration
- Run arbitrary commands as root
- Access SQL Server credentials
- Restart any service other than `lumos-cloud`
