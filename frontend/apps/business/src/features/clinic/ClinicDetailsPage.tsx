import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { type Clinic, type UpdateClinic, useClinic, useUpdateClinic } from '../../api/clinic';
import { useCurrentTenant } from '../../app/tenantContext';
import { FormError, PrimaryButton, TextField } from '../../components/Form';
import { useFieldError } from '../../components/fieldError';
import { ErrorState, Loading } from '../../components/States';
import { ClinicLogoSection } from './ClinicLogo';
import { useCanManageClinic } from './permissions';

const fields = ['name', 'legalName', 'taxNumber', 'registrationNumber', 'phone', 'email', 'website', 'address', 'city', 'defaultLocale'] as const;
const locales = ['hy-AM', 'ru-RU', 'en-US'] as const;

function toForm(clinic: Clinic): UpdateClinic {
  return {
    name: clinic.name,
    legalName: clinic.legalName ?? '',
    taxNumber: clinic.taxNumber ?? '',
    registrationNumber: clinic.registrationNumber ?? '',
    phone: clinic.phone ?? '',
    email: clinic.email ?? '',
    website: clinic.website ?? '',
    address: clinic.address ?? '',
    city: clinic.city ?? '',
    defaultLocale: clinic.defaultLocale,
  };
}

function DetailsForm({ clinic }: { clinic: Clinic }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const canManage = useCanManageClinic();
  const save = useUpdateClinic(tenant.id);
  const [form, setForm] = useState(() => toForm(clinic));
  const fieldError = useFieldError(save.error);
  const set = (key: keyof UpdateClinic) => (value: string) => {
    setForm((f) => ({ ...f, [key]: value }));
    save.reset();
  };
  const text = (key: Exclude<(typeof fields)[number], 'defaultLocale'>, extra: Partial<Parameters<typeof TextField>[0]> = {}) => (
    <TextField label={t(`clinic.field.${key}`)} name={key} value={form[key] ?? ''} onChange={set(key)} error={fieldError(key)} readOnly={!canManage} {...extra} />
  );

  return (
    <form
      className="max-w-2xl space-y-4"
      onSubmit={(e) => {
        e.preventDefault();
        save.mutate(form);
      }}
    >
      <div className="grid gap-4 sm:grid-cols-2">
        {text('name', { required: true })}
        {text('legalName')}
        {text('taxNumber', { inputMode: 'numeric', hint: t('clinic.hint.taxNumber') })}
        {text('registrationNumber')}
        {text('phone', { type: 'tel' })}
        {text('email', { type: 'email' })}
        {text('website', { type: 'url' })}
        {text('city')}
      </div>
      {text('address')}
      <div>
        <label htmlFor="field-defaultLocale" className="block text-sm font-medium text-slate-700">
          {t('clinic.field.defaultLocale')}
        </label>
        <select
          id="field-defaultLocale"
          value={form.defaultLocale}
          disabled={!canManage}
          onChange={(e) => set('defaultLocale')(e.target.value)}
          className="mt-1 rounded-md border border-slate-300 bg-white px-3 py-2 text-sm"
        >
          {locales.map((l) => (
            <option key={l} value={l}>
              {t(`clinic.locale.${l}`)}
            </option>
          ))}
        </select>
      </div>
      <p className="text-sm text-slate-500">{t('clinic.currencyNote', { currency: clinic.currency, timeZone: clinic.timeZoneId })}</p>
      <FormError error={save.error} fields={fields} />
      {canManage && (
        <div className="flex items-center gap-3">
          <PrimaryButton disabled={save.isPending}>{t('common.save')}</PrimaryButton>
          {save.isSuccess && (
            <span role="status" className="text-sm text-teal-700">
              {t('common.saved')}
            </span>
          )}
        </div>
      )}
    </form>
  );
}

export function ClinicDetailsPage() {
  const tenant = useCurrentTenant();
  const clinic = useClinic(tenant.id);
  if (clinic.isPending) return <Loading />;
  if (clinic.isError) return <ErrorState onRetry={() => void clinic.refetch()} />;
  return (
    <div className="space-y-6">
      <DetailsForm clinic={clinic.data} />
      <ClinicLogoSection />
    </div>
  );
}
