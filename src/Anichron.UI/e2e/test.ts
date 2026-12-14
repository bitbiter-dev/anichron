import { expect, test as base, type Page, type PageScreenshotOptions } from '@playwright/test';

export { expect };

const reportBinding = 'reportCspViolation';

interface Violation {
  directive: string;
  blockedURI: string;
  sourceFile: string;
}

export interface PageErrorOptions {
  failOnPageError: boolean;
}

interface PageChecks {
  capturing: number;
}

export type Capture = (page: Page, options?: PageScreenshotOptions) => Promise<Buffer>;

function networkOrigin(url: string) {
  const { protocol, origin } = new URL(url);
  return protocol === 'data:' || protocol === 'about:' ? undefined : origin;
}

const causedByScreenshot = ({ directive, sourceFile }: Violation) =>
  directive === 'style-src-elem' && sourceFile === '';

export const test = base.extend<
  PageErrorOptions & {
    pageChecks: PageChecks;
    capture: Capture;
  }
>({
  failOnPageError: [false, { option: true }],
  pageChecks: [
    async ({ context, baseURL }, use) => {
      const origin = new URL(baseURL ?? '').origin;
      const checks: PageChecks = { capturing: 0 };
      const pageErrors: string[] = [];
      const violations: string[] = [];
      const otherOrigins: string[] = [];
      const watch = (page: Page) => page.on('pageerror', (error) => pageErrors.push(error.message));
      context.pages().forEach(watch);
      context.on('page', watch);
      context.on('request', (request) => {
        const requested = networkOrigin(request.url());
        if (requested !== undefined && requested !== origin) otherOrigins.push(request.url());
      });
      await context.exposeBinding(reportBinding, (_source, violation: Violation) => {
        if (checks.capturing > 0 && causedByScreenshot(violation)) return;
        violations.push(`${violation.directive} ${violation.blockedURI}`);
      });
      await context.addInitScript({
        content: `document.addEventListener('securitypolicyviolation', (event) => {
          void window.${reportBinding}({
            directive: event.effectiveDirective,
            blockedURI: event.blockedURI,
            sourceFile: event.sourceFile,
          });
        });`,
      });

      await use(checks);

      expect(pageErrors, 'page errors').toEqual([]);
      expect(violations, 'CSP violations').toEqual([]);
      expect(otherOrigins, 'requests to other origins').toEqual([]);
    },
    { auto: true },
  ],
  capture: async ({ pageChecks }, use) => {
    await use(async (page, options) => {
      pageChecks.capturing++;
      try {
        const png = await page.screenshot(options);
        await page.evaluate('new Promise((settled) => requestAnimationFrame(settled))');
        return png;
      } finally {
        pageChecks.capturing--;
      }
    });
  },
});
