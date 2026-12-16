import { useRef } from 'react';
import { useTranslation } from 'react-i18next';
import { logoUrl, useClinicLogo, useClinicLogoActions } from '../../api/files';
import { useCurrentTenant } from '../../app/tenantContext';
import { FormError, SecondaryButton } from '../../components/Form';
import { useCanManageClinic } from './permissions';

/** The clinic logo (JPEG or PNG up to 1 MB). It is shown once the virus check passed. */
export function ClinicLogoSection() {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const canManage = useCanManageClinic();
  const logo = useClinicLogo(tenant.id);
  const { upload, remove } = useClinicLogoActions(tenant.id);
  const input = useRef<HTMLInputElement>(null);
  const status = logo.data?.status ?? 'None';
  return (
    <section className="max-w-2xl space-y-2 rounded-lg bg-white p-4 ring-1 ring-slate-200" aria-label={t('clinic.logo.title')}>
      <h3 className="font-medium">{t('clinic.logo.title')}</h3>
      {logo.data?.status === 'Ready' && logo.data.version ? (
        <img src={logoUrl(tenant.id, logo.data.version)} alt={t('clinic.logo.title')} className="max-h-24 max-w-64 object-contain" />
      ) : (
        <p className="text-sm text-slate-500" data-testid="logo-status">
          {t(`clinic.logo.status.${status}`)}
        </p>
      )}
      {canManage && (
        <div className="flex flex-wrap items-center gap-2">
          <label htmlFor="field-logo" className="text-sm font-medium text-slate-700">
            {t('clinic.logo.upload')}
          </label>
          <input
            id="field-logo"
            ref={input}
            type="file"
            accept=".jpg,.jpeg,.png,image/jpeg,image/png"
            disabled={upload.isPending}
            onChange={(e) => {
              const file = e.target.files?.[0];
              if (file) upload.mutate(file, { onSettled: () => { if (input.current) input.current.value = ''; } });
            }}
            className="text-sm"
          />
          {status !== 'None' && (
            <SecondaryButton disabled={remove.isPending} onClick={() => remove.mutate()}>
              {t('clinic.logo.remove')}
            </SecondaryButton>
          )}
        </div>
      )}
      <p className="text-xs text-slate-500">{t('clinic.logo.limits')}</p>
      <FormError error={upload.error ?? remove.error} fields={[]} />
    </section>
  );
}
