// PROTOTYPE, throwaway. Run: pnpm prototype:admin
import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { onArrowKey } from './prototype';
import { PrototypeAdmin } from './PrototypeAdmin';
import './prototype.css';

document.addEventListener('keydown', onArrowKey);
const root = document.getElementById('root');
if (root) {
  createRoot(root).render(
    <StrictMode>
      <PrototypeAdmin />
    </StrictMode>,
  );
}
