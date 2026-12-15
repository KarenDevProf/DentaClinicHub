import { useState } from 'react';
import { useTranslation } from 'react-i18next';

/** A name with an edit button; editing shows an input with save and cancel. */
export function InlineName({ value, label, canEdit, onSave }: { value: string; label: string; canEdit: boolean; onSave: (name: string) => void }) {
  const { t } = useTranslation();
  const [draft, setDraft] = useState<string | null>(null);

  if (draft === null) {
    return (
      <span className="flex items-center gap-1">
        <span>{value}</span>
        {canEdit && (
          <button type="button" aria-label={t('rooms.rename', { name: value })} onClick={() => setDraft(value)} className="px-1 text-slate-400 hover:text-teal-700">
            ✎
          </button>
        )}
      </span>
    );
  }

  return (
    <form
      className="flex items-center gap-1"
      onSubmit={(e) => {
        e.preventDefault();
        onSave(draft);
        setDraft(null);
      }}
    >
      <input
        aria-label={label}
        value={draft}
        required
        autoFocus
        onChange={(e) => setDraft(e.target.value)}
        className="rounded border border-slate-300 px-2 py-1 text-sm"
      />
      <button type="submit" aria-label={t('common.save')} className="px-1 text-teal-700">
        ✓
      </button>
      <button type="button" aria-label={t('common.cancel')} onClick={() => setDraft(null)} className="px-1 text-slate-400">
        ✕
      </button>
    </form>
  );
}
