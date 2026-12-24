/**
 * Hosted web origins call their own API directly: a static-site proxy may not forward WebSocket upgrades, and
 * hides each player's address from the API's rate limits. Any other origin (local dev, nginx) uses its own proxy.
 */
const BACKENDS: Readonly<Record<string, string>> = {
  'https://brain-arena-sepia.vercel.app': 'https://brainarena-api-eu56.onrender.com',
  'https://brainarena.net': 'https://api.brainarena.net'
};

/** Resolves an `/api` or `/hubs` path for the page's origin. Every other URL is returned untouched. */
export function backendUrl(path: string, origin: string = window.location.origin): string {
  const isBackendPath = path.startsWith('/api/') || path.startsWith('/hubs/');
  return isBackendPath && Object.hasOwn(BACKENDS, origin) ? BACKENDS[origin] + path : path;
}
