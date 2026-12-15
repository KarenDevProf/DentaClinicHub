import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { App } from './app/App';
import { initI18n } from './i18n';
import './index.css';

void initI18n();

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      staleTime: 30_000,
      refetchOnWindowFocus: false,
      // 4xx answers (no access, not found) are final; retry only network and server errors.
      retry: (failureCount, error) => failureCount < 2 && !(error instanceof Error && 'status' in error && Number(error.status) < 500),
    },
  },
});

const root = document.getElementById('root');
if (!root) {
  throw new Error('#root element is missing');
}

createRoot(root).render(
  <StrictMode>
    <QueryClientProvider client={queryClient}>
      <App />
    </QueryClientProvider>
  </StrictMode>,
);
