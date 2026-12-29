# Nginx Configuration

Nginx terminates TLS and reverse-proxies to Kestrel on `127.0.0.1:5140`. The public internet never reaches Kestrel directly.

## Template

`deploy/ubuntu/nginx/lumos.conf.template` provides two variants:

| Variant | Use | TLS |
|---|---|---|
| A — HTTPS | Production (requires domain + certificate) | Yes — TLS 1.2+, Let's Encrypt |
| B — HTTP (commented out) | SSH-tunnel diagnostics only; never with real data | No |

Replace `PLACEHOLDER_DOMAIN` with the actual domain and `LUMOS_INTERNAL_PORT` with the Kestrel port (default `5140`).

## Forwarded headers

Nginx sets three headers so Kestrel correctly identifies the client-facing scheme and host:

```nginx
proxy_set_header X-Forwarded-For   $proxy_add_x_forwarded_for;
proxy_set_header X-Forwarded-Proto $scheme;
proxy_set_header X-Forwarded-Host  $host;
```

Kestrel reads these via `UseForwardedHeaders()` (trusted from `127.0.0.1` only).

## WebSocket support

SignalR (Agent) and Gemini Live voice require WebSocket upgrade:

```nginx
proxy_set_header Upgrade    $http_upgrade;
proxy_set_header Connection $connection_upgrade;
proxy_read_timeout 86400s;
proxy_buffering off;
```

Add the upgrade map to the `http` block of `nginx.conf`:

```nginx
map $http_upgrade $connection_upgrade {
    default upgrade;
    ''      close;
}
```

## TLS settings

- Protocols: `TLSv1.2 TLSv1.3`
- Cipher suite: Mozilla Intermediate compatibility profile
- `ssl_prefer_server_ciphers off`
- `ssl_stapling on; ssl_stapling_verify on`
- HSTS: `max-age=63072000; includeSubDomains; preload`

## Security headers (Nginx layer)

```nginx
add_header Strict-Transport-Security "max-age=63072000; includeSubDomains; preload" always;
add_header X-Content-Type-Options    "nosniff" always;
add_header X-Frame-Options           "DENY" always;
add_header Referrer-Policy           "strict-origin-when-cross-origin" always;
add_header Content-Security-Policy   "default-src 'self'; script-src 'self' 'wasm-unsafe-eval'; ..." always;
```

`'wasm-unsafe-eval'` is required for Blazor WASM. Adjust `connect-src` to include `wss://PLACEHOLDER_DOMAIN` for SignalR.

## Request limits

```nginx
client_max_body_size    64k;
client_body_timeout     30s;
client_header_timeout   10s;
```

## Health liveness location

The `/health/live` location uses a shorter timeout for external monitoring probes:

```nginx
location /health/live {
    proxy_read_timeout 10s;
    ...
}
```

## Security rule

**Never expose the Kestrel port (`5140`) or the SQL Server port (`1433`) to the public internet.** The Nginx proxy is the only public listener.
