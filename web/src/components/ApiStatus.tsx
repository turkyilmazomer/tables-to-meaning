import { useEffect, useState } from 'react';
import { t } from '../i18n';

type Status = 'checking' | 'online' | 'offline';

/** Pings the API's /health endpoint once on load and speaks up only when the API cannot be reached. */
export function ApiStatus() {
  const [status, setStatus] = useState<Status>('checking');

  useEffect(() => {
    const controller = new AbortController();
    fetch('/health', { signal: controller.signal })
      .then((response) => {
        setStatus(response.ok ? 'online' : 'offline');
      })
      .catch((error: unknown) => {
        if (!controller.signal.aborted) {
          console.warn('API health check failed', error);
          setStatus('offline');
        }
      });
    return () => {
      controller.abort();
    };
  }, []);

  if (status !== 'offline') return null;
  return (
    <output className={`api-status api-status--${status}`} aria-live="polite">
      <span className="api-status__dot" aria-hidden="true" />
      {t('api.status.label')}: {t(`api.status.${status}`)}
    </output>
  );
}
