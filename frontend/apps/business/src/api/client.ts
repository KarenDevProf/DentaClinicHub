import { createApiClient, type Middleware } from '@dch/api-client';
import { currentLocation, loginUrl } from '../session/session';

let csrfToken: string | undefined;

/** Called once the BFF session is known; mutations then carry X-CSRF-TOKEN. */
export function setCsrfToken(token: string | undefined) {
  csrfToken = token;
}

/** The API answered 401: the BFF session is gone, so start a new login and come back here. */
const redirectOnUnauthorized: Middleware = {
  onResponse({ response }) {
    if (response.status === 401) {
      window.location.assign(loginUrl(currentLocation()));
    }
    return undefined;
  },
};

export const api = createApiClient({
  baseUrl: window.location.origin,
  getCsrfToken: () => csrfToken,
});
api.use(redirectOnUnauthorized);

/** Error with the HTTP status, so screens can tell "not found" (also a foreign clinic) from "forbidden". */
export class ApiError extends Error {
  constructor(
    public readonly status: number,
    message: string,
    /** From a 400 ProblemDetails: the request field (camelCase) and a stable code, see ValidationCodes on the server. */
    public readonly field?: string,
    public readonly code?: string,
    /** From a 409 SLOT_UNAVAILABLE: why the time cannot be booked (doctorBusy, chairBusy, outsideShift…). */
    public readonly reason?: string,
  ) {
    super(message);
    this.name = 'ApiError';
  }
}

function toApiError(result: { error?: unknown; response: Response }): ApiError {
  const status = result.response.status;
  const problem = (typeof result.error === 'object' && result.error !== null ? result.error : {}) as { field?: unknown; code?: unknown; reason?: unknown };
  return new ApiError(
    status,
    `${result.response.url} failed with ${status}`,
    typeof problem.field === 'string' ? problem.field : undefined,
    typeof problem.code === 'string' ? problem.code : undefined,
    typeof problem.reason === 'string' ? problem.reason : undefined,
  );
}

/** Turns an openapi-fetch result into data or a thrown ApiError (for TanStack Query). */
export function unwrap<T>(result: { data?: T; error?: unknown; response: Response }): T {
  if (result.data === undefined || result.error !== undefined) {
    throw toApiError(result);
  }
  return result.data;
}

/** For endpoints without a response body. */
export function ensureOk(result: { error?: unknown; response: Response }): void {
  if (!result.response.ok) {
    throw toApiError(result);
  }
}
