# HTTPS and domain configuration

TLS setup for LUMOS in production. TLS is terminated at Nginx; Kestrel serves plaintext on loopback.

## TLS termination

```
Client (browser / Agent)
    │  HTTPS port 443
    ▼
Nginx (TLS termination)
    │  HTTP 127.0.0.1:5140
    ▼
Kestrel (Lumos.Cloud)
```

Kestrel never handles TLS directly in production. Nginx handles TLS and forwards `X-Forwarded-Proto: https` so ASP.NET Core's `Request.IsHttps` reflects the client-facing scheme.

## Certificate

The recommended approach is Let's Encrypt with Certbot:

```
ssl_certificate     /etc/letsencrypt/live/<domain>/fullchain.pem;
ssl_certificate_key /etc/letsencrypt/live/<domain>/privkey.pem;
ssl_trusted_certificate /etc/letsencrypt/live/<domain>/chain.pem;
```

The ACME challenge is served by Nginx before redirecting HTTP to HTTPS:

```nginx
location /.well-known/acme-challenge/ {
    root /var/www/certbot;
}
```

## TLS settings

Minimum version: TLS 1.2. TLS 1.0 and 1.1 are not configured.

Cipher suite: Mozilla Intermediate compatibility profile (ECDHE-ECDSA and ECDHE-RSA with AES-GCM and ChaCha20, DHE-RSA-AES128-GCM-SHA256 for compatibility). `ssl_prefer_server_ciphers off`.

OCSP stapling:

```nginx
ssl_stapling on;
ssl_stapling_verify on;
resolver 8.8.8.8 8.8.4.4 valid=300s;
resolver_timeout 5s;
```

## HSTS

Nginx sets the HSTS header on all HTTPS responses:

```nginx
add_header Strict-Transport-Security "max-age=63072000; includeSubDomains; preload" always;
```

63072000 seconds = 2 years. Only enable `preload` after the domain is stable.

## Session settings

```nginx
ssl_session_timeout 1d;
ssl_session_cache shared:SSL:10m;
```

## HTTP to HTTPS redirect

The HTTP server block redirects all non-ACME traffic to HTTPS:

```nginx
location / {
    return 301 https://$host$request_uri;
}
```

## Agent TLS

The Windows Agent connects to the same HTTPS domain. Standard .NET certificate validation applies. No `ServerCertificateCustomValidationCallback` override is set. `TrustServerCertificate=true` is prohibited for both the Agent connection and SQL Server.

## SQL Server certificate (separate)

SQL Server 2025 on the same host also requires TLS:
- `Encrypt=true` in the LUMOS_DB_CONFIG connection string.
- `TrustServerCertificate=false` — configure a certificate for the SQL Server instance (self-signed registered via `mssql-conf` or CA-issued).

This is a separate certificate from the domain certificate used by Nginx.
