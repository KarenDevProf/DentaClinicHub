import { useTranslation } from 'react-i18next';
import { ApiError } from '../api/client';

/** Server validation error for one field (ProblemDetails field + code), translated. */
export function useFieldError(error: unknown) {
  const { t } = useTranslation();
  return (field: string): string | undefined =>
    error instanceof ApiError && error.field === field && error.code ? t(`validation.${error.code}`, { defaultValue: t('validation.invalid') }) : undefined;
}
