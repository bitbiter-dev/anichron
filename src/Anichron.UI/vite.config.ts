import optimizeLocales from '@react-aria/optimize-locales-plugin';
import babel from '@rolldown/plugin-babel';
import tailwindcss from '@tailwindcss/vite';
import react, { reactCompilerPreset } from '@vitejs/plugin-react';
import browserslistToEsbuild from 'browserslist-to-esbuild';
import { build, type Plugin } from 'vite';
import { VitePWA } from 'vite-plugin-pwa';
import { readdirSync, readFileSync } from 'node:fs';
import { readFile, writeFile } from 'node:fs/promises';
import { basename, join, resolve } from 'node:path';
import { promisify } from 'node:util';
import { brotliCompress, constants, gzip } from 'node:zlib';
import { defineConfig } from 'vitest/config';
import { withSurfaceColours } from './src/shared/ui/surface-colours';

function catalogLocales() {
  return readdirSync(new URL('src/i18n/locales', import.meta.url)).map((file) =>
    basename(file, '.json'),
  );
}

async function themeInit() {
  const output = await build({
    configFile: 'vite.theme-init.config.ts',
    logLevel: 'silent',
    build: { write: false },
  });
  const [bundle] = [output].flat();
  return bundle && 'output' in bundle ? bundle.output[0].code : '';
}

function themeInitInDev(): Plugin {
  return {
    name: 'theme-init-in-dev',
    apply: 'serve',
    configureServer(server) {
      server.middlewares.use('/theme-init.js', (_request, response, next) => {
        themeInit()
          .then((code) => {
            response.setHeader('Content-Type', 'text/javascript');
            response.end(code);
          })
          .catch(next);
      });
    },
  };
}

function themeInitInBuild(): Plugin {
  return {
    name: 'theme-init-in-build',
    apply: 'build',
    async generateBundle() {
      this.emitFile({ type: 'asset', fileName: 'theme-init.js', source: await themeInit() });
    },
  };
}

const compressedTypes = /\.(?:js|css|html|webmanifest|svg)$/;

async function writeCompressedCopies(file: string) {
  const original = await readFile(file);
  const [brotli, gzipped] = await Promise.all([
    promisify(brotliCompress)(original, {
      params: {
        [constants.BROTLI_PARAM_QUALITY]: constants.BROTLI_MAX_QUALITY,
        [constants.BROTLI_PARAM_SIZE_HINT]: original.length,
      },
    }),
    promisify(gzip)(original, { level: constants.Z_BEST_COMPRESSION }),
  ]);
  await Promise.all([writeFile(`${file}.br`, brotli), writeFile(`${file}.gz`, gzipped)]);
}

function precompressed(): Plugin {
  let outDir = '';
  return {
    name: 'precompressed',
    apply: 'build',
    configResolved(config) {
      outDir = resolve(config.root, config.build.outDir);
    },
    closeBundle: {
      order: 'post',
      async handler() {
        const files = readdirSync(outDir, { recursive: true, encoding: 'utf8' }).filter((file) =>
          compressedTypes.test(file),
        );
        await Promise.all(files.map((file) => writeCompressedCopies(join(outDir, file))));
      },
    },
  };
}

function fillSurfaceColours(text: string) {
  return withSurfaceColours(
    text,
    readFileSync(new URL('src/shared/ui/tokens.css', import.meta.url), 'utf8'),
  );
}

function filledManifest() {
  return fillSurfaceColours(
    readFileSync(new URL('src/app/manifest.webmanifest', import.meta.url), 'utf8'),
  );
}

function surfaceColourPlugin(): Plugin {
  return {
    name: 'surface-colours',
    transformIndexHtml: { order: 'pre', handler: fillSurfaceColours },
    transform(code, id) {
      return id.endsWith('/index.html?raw') ? fillSurfaceColours(code) : undefined;
    },
    configureServer(server) {
      server.middlewares.use('/manifest.webmanifest', (_request, response) => {
        response.setHeader('Content-Type', 'application/manifest+json');
        response.end(filledManifest());
      });
    },
    generateBundle() {
      this.emitFile({
        type: 'asset',
        fileName: 'manifest.webmanifest',
        source: filledManifest(),
      });
    },
  };
}

export default defineConfig({
  plugins: [
    surfaceColourPlugin(),
    optimizeLocales.vite({ locales: catalogLocales() }),
    react(),
    babel({ presets: [reactCompilerPreset()] }),
    tailwindcss(),
    themeInitInDev(),
    themeInitInBuild(),
    VitePWA({
      strategies: 'injectManifest',
      srcDir: 'src/app',
      filename: 'sw.ts',
      injectRegister: false,
      manifest: false,
      injectManifest: {
        globPatterns: ['index.html', 'theme-init.js', 'assets/**'],
        globIgnores: ['**/*.br', '**/*.gz'],
        rollupFormat: 'iife',
      },
    }),
    precompressed(),
  ],
  build: {
    target: browserslistToEsbuild(),
  },
  server: {
    proxy: {
      '/api': 'http://localhost:5207',
    },
  },
  test: {
    environment: 'jsdom',
    setupFiles: ['./src/test/setup.ts'],
    include: ['src/**/*.test.{ts,tsx}'],
    restoreMocks: true,
    isolate: false,
    testTimeout: 20_000,
    maxWorkers: process.env.CI ? undefined : 4,
    sequence: { shuffle: true },
    css: { include: [/\/tokens\.css/] },
    reporters: process.env.GITHUB_ACTIONS
      ? ['default', ['github-actions', { jobSummary: { enabled: false } }]]
      : ['default'],
  },
});
