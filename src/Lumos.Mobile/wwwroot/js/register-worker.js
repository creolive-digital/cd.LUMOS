// Offline behavior is publish-only; development worker intentionally has no fetch handler.
if ('serviceWorker' in navigator) {
    navigator.serviceWorker.register('service-worker.js', { updateViaCache: 'none' })
        .catch(() => { document.documentElement.dataset.offlineShell = 'unavailable'; });
}
