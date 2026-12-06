// Fetch düzeyinde sahte API: testler gerçek istemciyi (openapi-fetch + ara katman) çalıştırır.
import { vi } from 'vitest';

export type Handler = (request: Request) => Response | Promise<Response>;

export function mockFetch(handler: Handler) {
  const spy = vi.fn((input: Request) => Promise.resolve(handler(input)));
  vi.stubGlobal('fetch', spy);
  return spy;
}

export function json(status: number, body: unknown): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { 'Content-Type': status >= 400 ? 'application/problem+json' : 'application/json' },
  });
}

export function problem(status: number, title: string): Response {
  return json(status, { title, status });
}

/** Elle çözülen yanıt — yükleniyor durumlarını gözlemlemek için. */
export function deferred() {
  let resolve: (response: Response) => void = () => undefined;
  const promise = new Promise<Response>((r) => {
    resolve = r;
  });
  return { promise, resolve };
}

export const ORGANIZATION = {
  organizationName: 'Boreas Mühendislik A.Ş.',
  userName: 'Selim Boreas',
  role: 'owner',
} as const;
