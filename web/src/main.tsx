import { StrictMode, useSyncExternalStore } from 'react';
import { createRoot } from 'react-dom/client';
import { App } from './App';
import { LandingPage } from './components/LandingPage';
import { WatchView } from './components/WatchView';
import { exampleSample, routeOf } from './routes';
import './App.css';
import { getLocale, subscribeLocale } from './i18n';
import { initTheme } from './state/theme';

/** Re-renders the app when the UI language changes (state is kept: only the texts change). */
function Root() {
  useSyncExternalStore(subscribeLocale, getLocale);
  const route = routeOf(window.location.pathname, window.location.hash);
  switch (route.page) {
    case 'landing':
      return <LandingPage />;
    case 'example':
      return <WatchView exampleId={exampleSample} />;
    case 'watch':
      return <WatchView watchId={route.watchId} />;
    default:
      return <App />;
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
