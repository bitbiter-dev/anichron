import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { z } from 'zod/mini';
import { createApiClient } from '../api/client';
import { browserDisplay } from '../api/display';
import { browserTabs } from '../api/tabs';
import { createI18n } from '../i18n/i18n';
import { loaders, resolveLanguage } from '../i18n/languages';
import { applyGlass, glassDefault } from '../shared/glass';
import { App } from './App';
import { keepInstallPrompt } from './install';
import { createQueryClient } from './query-client';
import { registerServiceWorker } from './register-service-worker';
import { startApp } from './start-app';
import './styles.css';
import { createAppRouter } from './router';

applyGlass(glassDefault());

// The CSP forbids the eval that zod probes for.
z.config({ jitless: true });

const updates = registerServiceWorker(import.meta.env.PROD, () => {
  location.reload();
});
const install = keepInstallPrompt();
const tabs = browserTabs();
const browser = navigator.languages;
const i18n = createI18n(navigator.language, resolveLanguage(null, browser), loaders());
const router = createAppRouter(
  createApiClient(tabs, browserDisplay()),
  createQueryClient(),
  updates,
  install,
  { i18n, tabs, browser },
);
startApp(router.options.context);
const root = document.getElementById('root');
if (root) {
  createRoot(root).render(
    <StrictMode>
      <App router={router} i18n={i18n} />
    </StrictMode>,
  );
}
