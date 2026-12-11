// PROTOTYPE, throwaway. Run: pnpm prototype:home
import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { onArrowKey } from './prototype';
import { PrototypeHome } from './PrototypeHome';
import './prototype.css';

document.addEventListener('keydown', onArrowKey);
const root = document.getElementById('root');
if (root) {
  createRoot(root).render(
    <StrictMode>
      <PrototypeHome />
    </StrictMode>,
  );
}
