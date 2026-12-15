import { useTranslation } from 'react-i18next';
import type { Role } from '../../api/staff';

/** Role names in the interface language; a clinic's own role (no translation) shows its stored name. */
export function useRoleLabel() {
  const { t } = useTranslation();
  return (code: string, name?: string) => t(`role.${code}`, { defaultValue: name ?? code });
}

export function useRoleOptions(roles: readonly Role[] | undefined) {
  const label = useRoleLabel();
  return (roles ?? []).map((r) => ({ value: r.code, label: label(r.code, r.name) }));
}
