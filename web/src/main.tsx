import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { App } from './App';
import './styles/tokens.css';
import './styles/bundle.css';
import './styles/app.css';
import { applyStoredTheme } from './shell/theme';

applyStoredTheme();

// Deterministik mod (docs/testing.md): VITE_REDUCED_MOTION=1 → animasyon ve geçişler kapalı.
if (import.meta.env.VITE_REDUCED_MOTION === '1') {
  document.documentElement.dataset.motion = 'reduce';
}

const root = document.getElementById('root');
if (root === null) throw new Error('#root bulunamadı');

createRoot(root).render(
  <StrictMode>
    <App />
  </StrictMode>,
);
