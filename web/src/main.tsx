import { StrictMode, useSyncExternalStore } from 'react';
import { createRoot } from 'react-dom/client';
import { App } from './App';
import { watchIdOf } from './api/agent';
import { WatchView } from './components/WatchView';
import './App.css';
import { getLocale, subscribeLocale } from './i18n';

/** Re-renders the app when the UI language changes (state is kept: only the texts change). */
function Root() {
  useSyncExternalStore(subscribeLocale, getLocale);
  const watchId = watchIdOf(window.location.pathname);
  return watchId ? <WatchView watchId={watchId} /> : <App />;
}

const rootElement = document.getElementById('root');
if (!rootElement) {
  throw new Error('Root element #root not found.');
}

createRoot(rootElement).render(
  <StrictMode>
    <Root />
  </StrictMode>,
);
