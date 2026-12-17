import { watchIdOf } from './api/agent';

/** The pages of the single-page app. */
export type Route = { page: 'landing' } | { page: 'app' } | { page: 'example' } | { page: 'layers' } | { page: 'watch'; watchId: string };

/** The page for an address; an old link to `/#session=…` still opens the app with that session. */
export function routeOf(pathname: string, hash = ''): Route {
  const watchId = watchIdOf(pathname);
  if (watchId) return { page: 'watch', watchId };
  const path = pathname.replace(/\/+$/, '') || '/';
  if (path === '/app') return { page: 'app' };
  if (path === '/example') return { page: 'example' };
  if (path === '/layers') return { page: 'layers' };
  if (path === '/' && /(^#|&)session=/.test(hash)) return { page: 'app' };
  return path === '/' ? { page: 'landing' } : { page: 'app' };
}

/** The sample the read-only example shows. */
export const exampleSample = 'chinook';
