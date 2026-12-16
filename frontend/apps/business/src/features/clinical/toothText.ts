import { useTranslation } from 'react-i18next';
import type { ToothCondition } from '../../api/dentalChart';

/** A tooth's state in words: the chart never relies on colour alone. */
export function useDescribeTooth() {
  const { t } = useTranslation();
  return (conditions: ToothCondition[]) =>
    conditions.length === 0
      ? t('chart.noData')
      : conditions
          .map((c) => t(`chart.condition.${c.code}`) + (c.surfaces.length ? ` (${c.surfaces.map((s) => t(`chart.surface.${s}`)).join(', ')})` : ''))
          .join('; ');
}
