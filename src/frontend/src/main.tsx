import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import App from './App.tsx';
import { LinuxOverlayView } from './views/LinuxOverlayView.tsx';
import './index.css';

const isOverlayRoute = typeof window !== 'undefined' && window.location.hash === '#overlay';

createRoot(document.getElementById('root')!).render(
  <StrictMode>{isOverlayRoute ? <LinuxOverlayView /> : <App />}</StrictMode>
);
