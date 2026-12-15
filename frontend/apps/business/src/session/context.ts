import { createContext, useContext } from 'react';
import type { BffUser } from './session';

export const SessionContext = createContext<BffUser | null>(null);

/** The signed-in user. Only used below the session gate in App, so it is always set there. */
export function useSession(): BffUser {
  const user = useContext(SessionContext);
  if (!user) {
    throw new Error('useSession must be used inside a signed-in session');
  }
  return user;
}
