import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { z } from 'zod/mini';
import { createApiClient } from '../api/client';
import { browserDisplay } from '../api/display';
import { browserTabs } from '../api/tabs';
import { createI18n } from '../i18n/i18n';
import { App } from './App';
import { keepInstallPrompt } from './install';
import { createQueryClient } from './query-client';
import { registerServiceWorker } from './register-service-worker';
import { startApp } from './start-app';
import './styles.css';
import { createAppRouter } from './router';

// The CSP forbids the eval that zod probes for.
z.config({ jitless: true });

const updates = registerServiceWorker(import.meta.env.PROD, () => {
  location.reload();
});
const install = keepInstallPrompt();
const router = createAppRouter(
  createApiClient(browserTabs(), browserDisplay()),
  createQueryClient(),
  updates,
  install,
);
const i18n = createI18n(navigator.language);
startApp({ ...router.options.context, i18n });
const root = document.getElementById('root');
if (root) {
  createRoot(root).render(
    <StrictMode>
      <App router={router} i18n={i18n} />
    </StrictMode>,
  );
}
