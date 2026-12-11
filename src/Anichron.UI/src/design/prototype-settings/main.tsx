// PROTOTYPE, throwaway. Run: pnpm prototype:settings
import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { onArrowKey } from './prototype';
import { PrototypeSettings } from './PrototypeSettings';
import './prototype.css';

document.addEventListener('keydown', onArrowKey);
const root = document.getElementById('root');
if (root) {
  createRoot(root).render(
    <StrictMode>
      <PrototypeSettings />
    </StrictMode>,
  );
}
