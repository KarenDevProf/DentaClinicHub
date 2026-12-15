import { useTranslation } from 'react-i18next';
import { Navigate } from 'react-router';
import { visibleNavItems } from '../app/navigation';
import { useCurrentTenant } from '../app/tenantContext';
import { Notice } from '../components/States';

/** /t/:tenantId opens the first section the user may see. */
export function TenantHome() {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const [first] = visibleNavItems(tenant.myPermissions);
  return first ? <Navigate to={first.path} replace /> : <Notice>{t('home.noSections')}</Notice>;
}
