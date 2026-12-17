import { lazy, StrictMode, Suspense, useEffect, useReducer, useState, useSyncExternalStore } from 'react';
import { createRoot } from 'react-dom/client';
import { LandingPage } from './components/LandingPage';
import { exampleSample, routeOf } from './routes';
import './App.css';
import { getLocaleSnapshot, subscribeLocale } from './i18n';
import { initTheme } from './state/theme';

// The start page is in the first bundle; the workspace and the other pages load when they are opened.
const App = lazy(async () => ({ default: (await import('./App')).App }));
const LayersPage = lazy(async () => ({ default: (await import('./components/LayersPage')).LayersPage }));
const WatchView = lazy(async () => ({ default: (await import('./components/WatchView')).WatchView }));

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
    case 'layers':
      return <LayersPage />;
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
    <Suspense fallback={null}>
      <Root />
    </Suspense>
  </StrictMode>,
);
