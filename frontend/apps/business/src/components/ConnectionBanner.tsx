import { useSyncExternalStore } from 'react';
import { useTranslation } from 'react-i18next';

function subscribe(onChange: () => void) {
  window.addEventListener('online', onChange);
  window.addEventListener('offline', onChange);
  return () => {
    window.removeEventListener('online', onChange);
    window.removeEventListener('offline', onChange);
  };
}

/**
 * v2.1 §4: no offline mode, but a clear message when the connection drops. Screens keep showing the last data;
 * TanStack Query pauses requests and refreshes them when the browser is online again.
 */
export function ConnectionBanner() {
  const { t } = useTranslation();
  const online = useSyncExternalStore(subscribe, () => navigator.onLine);
  if (online) return null;
  return (
    <div role="alert" className="bg-amber-100 px-4 py-2 text-sm text-amber-900" data-testid="offline-banner">
      {t('connection.offline')}
    </div>
  );
}
