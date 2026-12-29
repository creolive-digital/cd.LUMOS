# Device enrollment

How Windows Agent devices are authorized to connect to LUMOS Cloud.

## Token model

Devices use pre-shared bearer tokens. Each device has:

- A **device ID** (`LUMOS_DEVICE_ID`): 1–64 ASCII alphanumeric characters, dots, underscores, or hyphens. Example: `pc-one`.
- A **device token** (`LUMOS_DEVICE_TOKEN`): 32 random bytes, Base64-encoded (44 characters). Generated once; stored securely.

## Cloud-side configuration

Cloud reads `LUMOS_DEVICE_TOKENS` at startup — a comma-separated list of `deviceId:token` pairs or bare tokens mapped to device IDs:

```
LUMOS_DEVICE_TOKENS=pc-one:<base64token1>,pc-two:<base64token2>
```

Credentials are loaded once at startup from `/etc/lumos/cloud.env` (file permissions: `root:lumos`, mode `0640`). A Cloud restart is required to add or revoke a device.

## Agent-side configuration

On the Windows Agent host, set as User environment variables:

```powershell
[Environment]::SetEnvironmentVariable('LUMOS_DEVICE_ID',    'pc-one', 'User')
[Environment]::SetEnvironmentVariable('LUMOS_DEVICE_TOKEN', '<token>', 'User')
```

Never store tokens in scripts, source files, or shell history.

## Token generation

```powershell
# Generate a new device token (run once per device):
[Convert]::ToBase64String((1..32 | ForEach-Object { [byte](Get-Random -Max 256) }))
# Or using .NET:
[Convert]::ToBase64String([System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32))
```

The resulting 44-character string is the device token.

## In-memory only

Device authentication state is in-memory only. Cloud restart loses all active agent connections and in-flight task state. No device credentials or connection state are written to the database.

## Revocation

To revoke a device:
1. Remove the device's entry from `LUMOS_DEVICE_TOKENS` in `/etc/lumos/cloud.env`.
2. Restart the Cloud service: `systemctl restart lumos-cloud`.
3. The Agent's reconnect attempts will be rejected.

## Security notes

- Device tokens are validated per-request. A compromised token can be revoked without affecting other devices.
- Tokens are never logged, never echoed in health endpoints, and never returned by any API.
- The Cloud server rejects connections from non-loopback IP addresses regardless of token validity (loopback enforcement middleware).
