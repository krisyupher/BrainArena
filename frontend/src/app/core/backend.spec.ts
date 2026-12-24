import { backendUrl } from './backend';

it('sends each hosted environment to its own API only', () => {
  expect(backendUrl('/hubs/room', 'https://brain-arena-sepia.vercel.app')).toBe('https://brainarena-api-eu56.onrender.com/hubs/room');
  expect(backendUrl('/api/rooms', 'https://brainarena.net')).toBe('https://api.brainarena.net/api/rooms');
  expect(backendUrl('/hubs/room', 'https://brainarena.net')).toBe('https://api.brainarena.net/hubs/room');
});

it('keeps relative paths on unknown origins and leaves other URLs alone', () => {
  for (const origin of ['http://localhost:4200', 'https://brain-arena-sepia.vercel.app.example.org', 'constructor']) {
    expect(backendUrl('/api/rooms', origin)).toBe('/api/rooms');
  }
  expect(backendUrl('https://example.org/api/x', 'https://brainarena.net')).toBe('https://example.org/api/x');
});
