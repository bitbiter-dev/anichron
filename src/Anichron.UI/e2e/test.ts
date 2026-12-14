import { expect, test as base } from '@playwright/test';

export interface PageErrorOptions {
  failOnPageError: boolean;
}

export const test = base.extend<PageErrorOptions & { pageErrors: undefined }>({
  failOnPageError: [false, { option: true }],
  pageErrors: [
    async ({ context, failOnPageError }, use) => {
      const errors: string[] = [];
      if (failOnPageError)
        context.on('weberror', (webError) => errors.push(webError.error().message));
      await use(undefined);
      expect(errors, 'uncaught page errors').toEqual([]);
    },
    { auto: true },
  ],
});

export { expect };
