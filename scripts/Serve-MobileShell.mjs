// Optional local published-shell test host. Node built-ins only; never exposes Cloud or a LAN listener.
import http from 'node:http';
import { readFile, realpath, stat } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import path from 'node:path';

const root = await realpath(fileURLToPath(new URL('../artifacts/task0301/publish/wwwroot/', import.meta.url)));
const routes = new Set(['/', '/onboarding', '/avatars', '/chat', '/devices', '/tasks', '/approvals', '/settings', '/login', '/not-found']);
const mime = { '.html': 'text/html; charset=utf-8', '.css': 'text/css; charset=utf-8', '.js': 'text/javascript; charset=utf-8',
    '.json': 'application/json', '.webmanifest': 'application/manifest+json', '.wasm': 'application/wasm', '.png': 'image/png', '.svg': 'image/svg+xml', '.dat': 'application/octet-stream', '.blat': 'application/octet-stream', '.dll': 'application/octet-stream' };

/** Serves only real files beneath the fixed published shell, with known-route fallback and no data API. */
async function serve(request, response) {
    try {
        if (request.method !== 'GET' && request.method !== 'HEAD') { response.writeHead(405).end(); return; }
        const url = new URL(request.url, 'http://127.0.0.1:5181');
        const pathname = decodeURIComponent(url.pathname);
        if (/^\/(?:api|auth|authentication|signin|signout|agentHub)(?:\/|$)/i.test(pathname)) { response.writeHead(404).end(); return; }
        if (pathname.includes('\\') || pathname.includes('\0')) { response.writeHead(400).end(); return; }
        const relative = routes.has(pathname) || !path.extname(pathname) ? 'index.html' : pathname.slice(1);
        const candidate = path.resolve(root, relative);
        if (!candidate.startsWith(root + path.sep)) { response.writeHead(404).end(); return; }
        const file = await realpath(candidate);
        if (!file.startsWith(root + path.sep)) { response.writeHead(404).end(); return; }
        const info = await stat(file);
        if (!info.isFile() || info.size > 32 * 1024 * 1024) { response.writeHead(404).end(); return; }
        const extension = path.extname(file);
        if (!(extension in mime)) { response.writeHead(404).end(); return; }
        response.writeHead(200, { 'Content-Type': mime[extension], 'Cache-Control': 'no-cache', 'X-Content-Type-Options': 'nosniff',
            'Referrer-Policy': 'no-referrer', 'Permissions-Policy': 'camera=(), microphone=(), geolocation=()' });
        response.end(request.method === 'HEAD' ? undefined : await readFile(file));
    } catch { if (!response.headersSent) response.writeHead(404); response.end(); }
}
const server = http.createServer({ requestTimeout: 10000, headersTimeout: 10000 }, serve);
server.listen(5181, '127.0.0.1', () => console.log('LUMOS PUBLISHED SHELL: http://127.0.0.1:5181 (loopback only; no backend)'));
process.on('SIGINT', () => server.close());
process.on('SIGTERM', () => server.close());
