# VPS Preflight Report — Template

This file is a template for the owner to fill in after running `deploy/ubuntu/vps-preflight.sh`.

## How to generate

```bash
# On the VPS (read-only — no changes made)
bash deploy/ubuntu/vps-preflight.sh > lumos-preflight-report.txt 2>&1
cat lumos-preflight-report.txt
```

## Checklist

Paste actual values from the preflight script output into each row.

### System

| Item | Expected | Actual |
|---|---|---|
| OS | Ubuntu 20.04+ LTS | _fill in_ |
| Architecture | x86_64 | _fill in_ |
| Free RAM | ≥ 2 GB | _fill in_ |
| Free disk / | ≥ 10 GB | _fill in_ |

### Ports

| Port | Expected state | Actual |
|---|---|---|
| 5150 (public HTTPS) | Available | _fill in_ |
| 5140 (Kestrel loopback) | Available | _fill in_ |
| 1433 (SQL Server) | Bound to 127.0.0.1 only | _fill in_ |
| 80 (Nginx HTTP) | In use by Nginx | _fill in_ |
| 443 (Nginx HTTPS) | Available or Nginx | _fill in_ |

**Decision: selected public port** — ___________  
**Decision: selected internal port** — ___________

### Nginx

| Item | Expected | Actual |
|---|---|---|
| Installed | Yes | _fill in_ |
| Config test | OK | _fill in_ |
| Service active | Yes | _fill in_ |
| Existing sites | Known sites only | _fill in_ |

### Docker and SQL Server

| Item | Expected | Actual |
|---|---|---|
| Docker installed | Yes | _fill in_ |
| SQL Server container running | Yes | _fill in_ |
| SQL Server bound port | 127.0.0.1:1433 only | _fill in_ |
| Firewall blocks public 1433 | Yes | _fill in_ |

**Container name**: ___________  
**Docker image**: ___________

### TLS

| Item | Expected | Actual |
|---|---|---|
| sslip.io resolves correctly | 207-180-224-129 | _fill in_ |
| Let's Encrypt cert path | /etc/letsencrypt/live/207-180-224-129.sslip.io/ | _fill in_ |
| Cert expiry | > 60 days | _fill in_ |

**TLS decision**: obtain cert for `207-180-224-129.sslip.io` via Certbot before bootstrap.

### Existing LUMOS installation

| Item | Expected | Actual |
|---|---|---|
| /opt/lumos exists | No (first bootstrap) | _fill in_ |
| lumos-cloud service | Not found (first bootstrap) | _fill in_ |
| /etc/lumos exists | No (first bootstrap) | _fill in_ |

### Firewall

| Rule | Expected | Actual |
|---|---|---|
| ufw or firewalld active | Yes | _fill in_ |
| Port 5150 open in host firewall | Yes (after bootstrap) | _fill in_ |
| Port 1433 blocked from public | Yes | _fill in_ |
| Contabo portal firewall checked | Yes (manual step) | _fill in_ |

## Blocking issues

List any findings that must be resolved before `bootstrap.sh` can run:

1. _none identified yet_

## Decision record

- **Selected public port**: 5150
- **Selected internal Kestrel port**: 5140
- **Hostname for TLS**: 207-180-224-129.sslip.io
- **SQL Server container name**: _fill in_
- **Bootstrap approved**: _Yes / No — pending resolution of above items_

## Date and owner

**Preflight run date**: _fill in_  
**Reviewed by**: _fill in_
