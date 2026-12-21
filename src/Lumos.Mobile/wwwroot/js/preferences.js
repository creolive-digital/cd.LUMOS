// The only persisted browser data is the closed, nonsecret UI schema validated in C#.
// No API calls, authentication, telemetry, device permissions, audio capture or offline replay.
(() => {
    const key = 'lumos.ui-preferences.v1';
    window.lumosPreferences = Object.freeze({
        read() {
            try {
                const value = window.localStorage.getItem(key);
                return { value: value && value.length <= 256 ? value : null, available: true };
            } catch { return { value: null, available: false }; }
        },
        write(value) {
            if (typeof value !== 'string' || value.length > 256) return false;
            try { window.localStorage.setItem(key, value); return true; }
            catch { return false; }
        }
    });
})();
