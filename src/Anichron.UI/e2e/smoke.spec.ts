import { expect, test } from './test';
import { expectAccessible } from './accessibility';
import { text } from './locale';

const appPolicy =
  "default-src 'self'; script-src 'self'; style-src 'self'; img-src 'self' blob: data:; " +
  "media-src 'self' blob:; connect-src 'self'; worker-src 'self'; manifest-src 'self'; " +
  "font-src 'self'; object-src 'none'; base-uri 'none'; form-action 'self'; " +
  "frame-ancestors 'none'; require-trusted-types-for 'script'";

test('the app loads with its headers and caching', async ({ page, context }) => {
  const assetCaching: (string | undefined)[] = [];
  context.on('response', (response) => {
    if (new URL(response.url()).pathname.startsWith('/assets/'))
      assetCaching.push(response.headers()['cache-control']);
  });

  const response = await page.goto('/');

  await expect(page.getByRole('heading', { level: 1, name: text('login.title') })).toBeVisible();
  await expect(page).toHaveURL('/login?redirect=%2F');
  const headers = response?.headers() ?? {};
  expect(headers['content-security-policy']).toBe(appPolicy);
  expect(headers['referrer-policy']).toBe('same-origin');
  expect(headers['x-content-type-options']).toBe('nosniff');
  expect(headers['permissions-policy']).toBe(
    'accelerometer=(), camera=(), geolocation=(), gyroscope=(), magnetometer=(), microphone=(), payment=(), usb=()',
  );
  expect(headers['cache-control']).toBe('no-cache');
  expect(assetCaching).not.toHaveLength(0);
  expect(assetCaching).toEqual(assetCaching.map(() => 'public, max-age=31536000, immutable'));

  await expectAccessible(page);
});

test('an unknown API path is a JSON 404 with the API headers, never the app', async ({
  request,
}) => {
  const response = await request.get('/api/v1/nothing-here');

  expect(response.status()).toBe(404);
  expect(response.headers()['content-type']).toContain('application/problem+json');
  expect(response.headers()['content-security-policy']).toBe("frame-ancestors 'none'");
  expect(response.headers()['x-content-type-options']).toBe('nosniff');
});

test('the UI files come back in the coding the request allows, never the API', async ({
  request,
}) => {
  const fetchWith = (path: string, acceptEncoding: string) =>
    request.get(path, { headers: { 'accept-encoding': acceptEncoding } });
  const index = await (await fetchWith('/', 'identity')).text();
  const mainScript = /<script type="module"[^>]* src="([^"]+)"/.exec(index)?.[1] ?? '';
  expect(mainScript).toMatch(/^\/assets\//);

  for (const [path, acceptEncoding, coding] of [
    [mainScript, 'br, gzip', 'br'],
    [mainScript, 'gzip', 'gzip'],
    [mainScript, 'identity', undefined],
    ['/sw.js', 'br', 'br'],
    ['/theme-init.js', 'gzip', 'gzip'],
    ['/manifest.webmanifest', 'br', 'br'],
    ['/login', 'br, gzip', 'br'],
  ] as const) {
    const response = await fetchWith(path, acceptEncoding);
    const headers = response.headers();
    expect(response.status(), `${path} ${acceptEncoding}`).toBe(200);
    expect(headers['content-encoding'], `${path} ${acceptEncoding}`).toBe(coding);
    expect(headers['vary'], `${path} ${acceptEncoding}`).toBe('Accept-Encoding');
  }
  const api = await fetchWith('/api/v1/healthz', 'br, gzip');
  expect(api.headers()['content-encoding']).toBeUndefined();
});
