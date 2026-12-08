import { StrictMode, useEffect, useReducer, useState, useSyncExternalStore } from 'react';
import { createRoot } from 'react-dom/client';
import { App } from './App';
import { LandingPage } from './components/LandingPage';
import { WatchView } from './components/WatchView';
import { exampleSample, routeOf } from './routes';
import './App.css';
import { getLocaleSnapshot, subscribeLocale } from './i18n';
import { initTheme } from './state/theme';

/**
 * Picks the page for the address and re-renders when the UI language changes (state is kept: only the texts change).
 * A file chosen on the start page opens the workspace in place, so the file itself can be handed over.
 */
function Root() {
  useSyncExternalStore(subscribeLocale, getLocaleSnapshot);
  const [upload, setUpload] = useState<File | null>(null);
  const [, rerender] = useReducer((count: number) => count + 1, 0);
  useEffect(() => {
    window.addEventListener('popstate', rerender);
    return () => {
      window.removeEventListener('popstate', rerender);
    };
  }, []);
  const route = routeOf(window.location.pathname, window.location.hash);
  switch (route.page) {
    case 'landing':
      return (
        <LandingPage
          onUpload={(file) => {
            window.history.pushState(null, '', '/app');
            setUpload(file);
          }}
        />
      );
    case 'example':
      return <WatchView exampleId={exampleSample} />;
    case 'watch':
      return <WatchView watchId={route.watchId} />;
    default:
      return <App initialUpload={upload} />;
  }
}

initTheme();

const rootElement = document.getElementById('root');
if (!rootElement) {
  throw new Error('Root element #root not found.');
}

createRoot(rootElement).render(
  <StrictMode>
    <Root />
  </StrictMode>,
);
