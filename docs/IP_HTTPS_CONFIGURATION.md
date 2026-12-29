# IP-Based HTTPS Configuration — LUMOS

## Why IP-based HTTPS

LUMOS is deployed on a Contabo VPS at IP 207.180.224.129 with no registered domain. HTTPS is required for:
- Microphone access in the browser (browsers block `getUserMedia` on non-HTTPS origins)
- Secure browser authentication (session cookies, `Secure` flag)
- Secure WebSocket connections for SignalR
- Let's Encrypt TLS (which requires a DNS name, not an IP)

## Solution: sslip.io wildcard DNS

[sslip.io](https://sslip.io) is a free, public wildcard DNS service that maps hostnames to embedded IP addresses:

```
207-180-224-129.sslip.io  →  resolves to  →  207.180.224.129
```

This creates a DNS name that Let's Encrypt can issue a certificate for, without requiring a domain registration.

## Hostname

```
207-180-224-129.sslip.io
```

This name is public and permanent as long as sslip.io operates. No registration, no annual fee.

## Certificate issuance

```bash
# On VPS, as root
# Ensure Nginx is running (sslip.io must route to this server)
certbot certonly --nginx -d 207-180-224-129.sslip.io
```

Certbot performs the ACME HTTP-01 challenge via Nginx on port 80. The certificate is issued to the sslip.io hostname.

Certificate paths after issuance:
```
/etc/letsencrypt/live/207-180-224-129.sslip.io/fullchain.pem
/etc/letsencrypt/live/207-180-224-129.sslip.io/privkey.pem
```

## Auto-renewal

Certbot installs a systemd timer by default. Verify it is enabled:

```bash
systemctl list-timers certbot*
# or
systemctl enable --now certbot.timer
```

Certificates auto-renew at 60 days (before 90-day expiry). The Nginx plugin reloads Nginx after renewal.

## Nginx HTTPS configuration

The Nginx template installed by bootstrap.sh configures:

```nginx
server {
    listen 5150 ssl http2;
    server_name 207-180-224-129.sslip.io;

    ssl_certificate /etc/letsencrypt/live/207-180-224-129.sslip.io/fullchain.pem;
    ssl_certificate_key /etc/letsencrypt/live/207-180-224-129.sslip.io/privkey.pem;
    ssl_protocols TLSv1.2 TLSv1.3;
    ssl_prefer_server_ciphers on;
    ssl_ciphers ECDHE-ECDSA-AES128-GCM-SHA256:ECDHE-RSA-AES128-GCM-SHA256:...;
    ssl_session_cache shared:SSL:10m;
    ssl_session_timeout 1d;

    # HSTS (Nginx adds Strict-Transport-Security; application also adds it)
    add_header Strict-Transport-Security "max-age=31536000" always;

    location / {
        proxy_pass http://127.0.0.1:5140;
        proxy_http_version 1.1;
        proxy_set_header Upgrade $http_upgrade;
        proxy_set_header Connection $connection_upgrade;
        proxy_set_header Host $host;
        proxy_set_header X-Real-IP $remote_addr;
        proxy_set_header X-Forwarded-For $proxy_add_x_forwarded_for;
        proxy_set_header X-Forwarded-Proto $scheme;
    }
}
```

## Production configuration (`production.json`)

```json
{
  "publicOrigin": "https://207-180-224-129.sslip.io:5150",
  "trustedProxies": "127.0.0.1",
  "internalPort": 5140,
  "browserPort": 0,
  "requireHttps": true
}
```

`browserPort: 0` means Nginx handles TLS — Kestrel only listens on the loopback HTTP port 5140.

## Microphone access

Microphone access via `getUserMedia` requires a **secure origin** (HTTPS or localhost). The sslip.io HTTPS origin qualifies. The application sends:

```
Permissions-Policy: microphone=(self), camera=(), geolocation=()
```

This allows microphone access from the same origin and blocks camera/geolocation.

## Limitations

- **sslip.io dependency**: if sslip.io is unavailable, DNS resolution fails. The service has been stable since 2014 but is a third-party dependency.
- **No custom branding**: the URL is not user-friendly. When a domain is registered, update `publicOrigin` and re-issue the cert.
- **IP change**: if the VPS IP changes, the sslip.io hostname changes. Update `publicOrigin` and re-issue the cert.

## Domain migration (future)

When a domain is registered (e.g. `lumos.example.com`):

1. Point DNS `A` record to `207.180.224.129`
2. `certbot certonly --nginx -d lumos.example.com`
3. Update Nginx config: `server_name lumos.example.com`
4. Update `production.json`: `publicOrigin: https://lumos.example.com`
5. Restart Nginx and lumos-cloud: `systemctl restart nginx lumos-cloud`

No code changes required — `publicOrigin` is configuration.
