import { useTranslation } from 'react-i18next';
import type { Category } from '../../api/catalog';

/** Standard categories are translated by code; the clinic's own show their name. */
export function useCategoryLabel() {
  const { t } = useTranslation();
  return (c: Category) => c.name ?? t(`category.${c.code ?? ''}`, { defaultValue: c.code ?? '' });
}
