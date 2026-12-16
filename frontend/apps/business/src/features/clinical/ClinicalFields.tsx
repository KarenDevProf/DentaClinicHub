import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { useDentalCatalog } from '../../api/dentalChart';
import { useCurrentTenant } from '../../app/tenantContext';
import { FormError, PrimaryButton, SecondaryButton, SelectField, TextField } from '../../components/Form';

/** A small "withdraw with a reason" form: nothing is deleted, the reason is kept with the record. */
export function ReasonAction({ label, confirm, pending, error, onSubmit }: {
  label: string; confirm: string; pending: boolean; error: unknown; onSubmit: (reason: string, done: () => void) => void;
}) {
  const { t } = useTranslation();
  const [open, setOpen] = useState(false);
  const [reason, setReason] = useState('');
  if (!open) return <SecondaryButton onClick={() => setOpen(true)}>{label}</SecondaryButton>;
  return (
    <form className="mt-2 flex flex-wrap items-end gap-2" onSubmit={(e) => { e.preventDefault(); onSubmit(reason, () => setOpen(false)); }}>
      <div className="w-72">
        <TextField label={t('treatment.reason')} name={`reason-${label}`} value={reason} onChange={setReason} required />
      </div>
      <PrimaryButton disabled={pending}>{confirm}</PrimaryButton>
      <SecondaryButton onClick={() => setOpen(false)}>{t('common.cancel')}</SecondaryButton>
      <FormError error={error} fields={[]} />
    </form>
  );
}

export function ToothSelect({ value, onChange, name }: { value: string; onChange: (v: string) => void; name: string }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const catalog = useDentalCatalog(tenant.id);
  return (
    <SelectField
      label={t('treatment.tooth')}
      name={name}
      value={value}
      onChange={onChange}
      disabled={false}
      error={undefined}
      options={[{ value: '', label: t('treatment.noTooth') }, ...(catalog.data?.teeth ?? []).map((x) => ({ value: String(x.tooth), label: String(x.tooth) }))]}
    />
  );
}

/** Checkboxes for the surfaces the chosen tooth has (the catalog comes from the server). */
export function SurfacePicker({ tooth, value, onChange }: { tooth: string; value: string[]; onChange: (v: string[]) => void }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const catalog = useDentalCatalog(tenant.id);
  const surfaces = catalog.data?.teeth.find((x) => String(x.tooth) === tooth)?.surfaces ?? [];
  if (surfaces.length === 0) return null;
  return (
    <fieldset className="flex flex-wrap gap-3 sm:col-span-2" aria-label={t('treatment.surfaces')}>
      <legend className="text-sm font-medium text-slate-700">{t('treatment.surfaces')}</legend>
      {surfaces.map((s) => (
        <label key={s} className="flex items-center gap-1 text-xs">
          <input type="checkbox" checked={value.includes(s)} onChange={() => onChange(value.includes(s) ? value.filter((x) => x !== s) : [...value, s])} />
          {t(`chart.surface.${s}`)}
        </label>
      ))}
    </fieldset>
  );
}
