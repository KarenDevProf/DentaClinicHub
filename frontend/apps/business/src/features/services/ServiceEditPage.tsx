import { useState } from 'react';
import { useTranslation } from 'react-i18next';
import { Link, useNavigate, useParams } from 'react-router';
import { type Service, useCategories, useServiceActions, useServices } from '../../api/catalog';
import { useCurrentTenant } from '../../app/tenantContext';
import { FormError, PrimaryButton, SecondaryButton, SelectField, TextField } from '../../components/Form';
import { useFieldError } from '../../components/fieldError';
import { ErrorState, Loading, Notice } from '../../components/States';
import { useCanManageClinic } from '../clinic/permissions';
import { useCategoryLabel } from './categoryLabel';
import { PricesSection } from './PricesSection';
import { ServiceDoctorsSection } from './ServiceDoctorsSection';

const fields = ['name', 'categoryId', 'durationMinutes', 'description', 'classificationCode', 'healthServiceCode', 'amount', 'recallIntervalMonths', 'chartCondition'] as const;
// What a done procedure leaves on the tooth (task 4.4); the server checks the value.
const chartEffects = ['filling', 'crown', 'implant', 'rootCanal', 'bridge', 'missing'] as const;

function ServiceForm({ service }: { service?: Service }) {
  const { t } = useTranslation();
  const tenant = useCurrentTenant();
  const navigate = useNavigate();
  const canManage = useCanManageClinic();
  const categories = useCategories(tenant.id);
  const label = useCategoryLabel();
  const { save, setArchived } = useServiceActions(tenant.id, service?.id);
  const [form, setForm] = useState({
    name: service?.name ?? '',
    categoryId: service?.categoryId ?? '',
    durationMinutes: String(service?.durationMinutes ?? 30),
    description: service?.description ?? '',
    classificationCode: service?.classificationCode ?? '',
    healthServiceCode: service?.healthServiceCode ?? '',
    price: '',
    recallIntervalMonths: service?.recallIntervalMonths != null ? String(service.recallIntervalMonths) : '',
    chartCondition: service?.chartCondition ?? '',
  });
  const fieldError = useFieldError(save.error);
  const set = (key: keyof typeof form) => (value: string) => {
    setForm((f) => ({ ...f, [key]: value }));
    save.reset();
  };
  const options = (categories.data ?? []).filter((c) => !c.isArchived || c.id === service?.categoryId);
  const readOnly = !canManage;

  return (
    <form
      className="max-w-3xl space-y-4"
      onSubmit={(e) => {
        e.preventDefault();
        save.mutate(
          {
            categoryId: form.categoryId,
            name: form.name,
            description: form.description || null,
            durationMinutes: Number(form.durationMinutes),
            classificationCode: form.classificationCode || null,
            healthServiceCode: form.healthServiceCode || null,
            price: !service && form.price !== '' ? Number(form.price) : null,
            recallIntervalMonths: form.recallIntervalMonths !== '' ? Number(form.recallIntervalMonths) : null,
            chartCondition: form.chartCondition || null,
          },
          { onSuccess: (saved) => !service && void navigate(`../${saved.id}`, { relative: 'path', replace: true }) },
        );
      }}
    >
      <Link to=".." relative="path" className="text-sm text-teal-700 hover:underline">
        ← {t('services.backToList')}
      </Link>
      <h2 className="text-lg font-semibold">{service ? service.name : t('services.new')}</h2>
      {service?.isArchived && <Notice>{t('services.archivedNotice')}</Notice>}
      <div className="grid gap-4 sm:grid-cols-2">
        <TextField label={t('services.name')} name="name" value={form.name} onChange={set('name')} error={fieldError('name')} readOnly={readOnly} required />
        <div>
          <label htmlFor="field-categoryId" className="block text-sm font-medium text-slate-700">
            {t('services.category')}
            <span className="text-red-600"> *</span>
          </label>
          <select
            id="field-categoryId"
            required
            disabled={readOnly}
            value={form.categoryId}
            onChange={(e) => set('categoryId')(e.target.value)}
            className="mt-1 block w-full rounded-md border border-slate-300 bg-white px-3 py-2 text-sm"
          >
            <option value="" />
            {options.map((c) => (
              <option key={c.id} value={c.id}>
                {label(c)}
              </option>
            ))}
          </select>
          {fieldError('categoryId') && <p className="mt-1 text-sm text-red-700">{fieldError('categoryId')}</p>}
        </div>
        <TextField
          label={t('services.durationMinutes')}
          name="durationMinutes"
          inputMode="numeric"
          value={form.durationMinutes}
          onChange={set('durationMinutes')}
          error={fieldError('durationMinutes')}
          readOnly={readOnly}
          required
          hint={t('services.durationHint')}
        />
        <TextField
          label={t('services.recallMonths')}
          name="recallIntervalMonths"
          inputMode="numeric"
          value={form.recallIntervalMonths}
          onChange={set('recallIntervalMonths')}
          error={fieldError('recallIntervalMonths')}
          readOnly={readOnly}
          hint={t('services.recallHint')}
        />
        <SelectField
          label={t('services.chartCondition')}
          name="chartCondition"
          value={form.chartCondition}
          onChange={set('chartCondition')}
          disabled={readOnly}
          error={fieldError('chartCondition')}
          options={[{ value: '', label: t('services.chartConditionNone') }, ...chartEffects.map((c) => ({ value: c, label: t(`chart.condition.${c}`) }))]}
        />
        {!service && (
          <TextField label={t('services.firstPrice')} name="price" inputMode="numeric" value={form.price} onChange={set('price')} error={fieldError('amount')} readOnly={readOnly} hint={t('services.amdHint')} />
        )}
        <TextField label={t('services.classificationCode')} name="classificationCode" value={form.classificationCode} onChange={set('classificationCode')} error={fieldError('classificationCode')} readOnly={readOnly} hint={t('services.receiptHint')} />
        <TextField label={t('services.healthServiceCode')} name="healthServiceCode" value={form.healthServiceCode} onChange={set('healthServiceCode')} error={fieldError('healthServiceCode')} readOnly={readOnly} />
      </div>
      <TextField label={t('services.description')} name="description" value={form.description} onChange={set('description')} error={fieldError('description')} readOnly={readOnly} />
      <FormError error={save.error ?? setArchived.error} fields={fields} />
      {canManage && (
        <div className="flex flex-wrap items-center gap-3">
          <PrimaryButton disabled={save.isPending}>{t('common.save')}</PrimaryButton>
          {save.isSuccess && (
            <span role="status" className="text-sm text-teal-700">
              {t('common.saved')}
            </span>
          )}
          {service && (
            <span className="ml-auto">
              <SecondaryButton disabled={setArchived.isPending} onClick={() => setArchived.mutate(!service.isArchived)}>
                {service.isArchived ? t('services.restore') : t('services.archive')}
              </SecondaryButton>
            </span>
          )}
        </div>
      )}
    </form>
  );
}

export function ServiceEditPage() {
  const { t } = useTranslation();
  const { serviceId } = useParams();
  const tenant = useCurrentTenant();
  const canManage = useCanManageClinic();
  const services = useServices(tenant.id);

  if (serviceId === 'new') return canManage ? <ServiceForm /> : <Notice>{t('forbidden')}</Notice>;
  if (services.isPending) return <Loading />;
  if (services.isError) return <ErrorState onRetry={() => void services.refetch()} />;
  const service = services.data.find((s) => s.id === serviceId);
  if (!service) return <Notice>{t('notFound.title')}</Notice>;
  return (
    <div className="space-y-10">
      <ServiceForm key={`${service.id}-${service.isArchived}`} service={service} />
      <PricesSection service={service} />
      <ServiceDoctorsSection key={service.doctors.map((d) => `${d.membershipId}:${d.durationMinutes ?? ''}`).join()} service={service} />
    </div>
  );
}
