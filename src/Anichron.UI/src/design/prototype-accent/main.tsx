// PROTOTYPE, throwaway: the design page under the lagoon accent. Run: pnpm prototype:accent
import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import tokens from '../../shared/ui/tokens.css?raw';
import { DesignApp } from '../DesignApp';
import './accent.css';

const root = document.getElementById('root');
if (root) {
  createRoot(root).render(
    <StrictMode>
      <DesignApp tokens={tokens} />
    </StrictMode>,
  );
}
