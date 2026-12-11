import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import tokens from '../shared/ui/tokens.css?raw';
import { DesignApp } from './DesignApp';
import './design.css';

const root = document.getElementById('root');
if (root) {
  createRoot(root).render(
    <StrictMode>
      <DesignApp tokens={tokens} />
    </StrictMode>,
  );
}
