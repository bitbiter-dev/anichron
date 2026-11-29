import { HttpResponse } from 'msw';
import { createOpenApiHttp } from 'openapi-msw';
import type { paths } from '../../api/generated/v1';

const http = createOpenApiHttp<paths>();

type Answer = Response | Promise<Response | undefined> | undefined;

export function proxyAnswers(
  received: string[] = [],
  answer: (url: string) => Answer = () => undefined,
) {
  return http.get('/api/v1/proxies/{assetId}/{type}', async ({ request, response }) => {
    const { pathname, search } = new URL(request.url);
    const url = pathname + search;
    received.push(url);
    return response.untyped(
      (await answer(url)) ?? new HttpResponse(new Uint8Array([1]), { status: 200 }),
    );
  });
}

export function holdProxy(url: string, received: string[] = []) {
  let answer: (value: undefined) => void = () => undefined;
  const held = new Promise<undefined>((resolve) => {
    answer = resolve;
  });
  return {
    handler: proxyAnswers(received, (asked) => (asked === url ? held : undefined)),
    release: () => {
      answer(undefined);
    },
  };
}

export function stalledProxy(url: string, aborted: string[], received: string[] = []) {
  return http.get('/api/v1/proxies/{assetId}/{type}', ({ request, response }) => {
    const { pathname, search } = new URL(request.url);
    const asked = pathname + search;
    received.push(asked);
    if (asked !== url)
      return response.untyped(new HttpResponse(new Uint8Array([1]), { status: 200 }));
    request.signal.addEventListener('abort', () => {
      aborted.push(asked);
    });
    return new Promise<never>(() => undefined);
  });
}
