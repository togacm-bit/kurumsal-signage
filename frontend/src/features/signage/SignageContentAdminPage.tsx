import { useEffect, useState, type ChangeEvent, type FormEvent } from 'react';
import {
  ApiError,
  createSignageContent,
  deleteSignageContent,
  listSignageContents,
  reorderSignageContents,
  updateSignageContent,
  type SignageContentInput,
  type SignageContentSummary,
  type SignageContentType
} from '../../shared/api/client';
import { texts } from '../../shared/texts';
import {
  Button,
  FormField,
  LiveMessage,
  Notice,
  PageHeader,
  StatusBadge
} from '../../shared/ui';

const contentTypeOptions: { value: SignageContentType; label: string }[] = [
  { value: 'Text', label: texts.signageContentTypeText },
  { value: 'Image', label: texts.signageContentTypeImage },
  { value: 'Video', label: texts.signageContentTypeVideo },
  { value: 'Slide', label: texts.signageContentTypeSlide },
  { value: 'Pdf', label: texts.signageContentTypePdf },
  { value: 'WebPage', label: texts.signageContentTypeWebPage }
];

const acceptByType: Partial<Record<SignageContentType, string>> = {
  Image: 'image/jpeg,image/png,image/webp',
  Slide: 'image/jpeg,image/png,image/webp',
  Video: 'video/mp4,video/webm',
  Pdf: 'application/pdf'
};

function typeLabel(type: SignageContentType): string {
  return contentTypeOptions.find((option) => option.value === type)?.label ?? type;
}

function messageOf(error: unknown): string {
  return error instanceof ApiError && error.title ? error.title : texts.requestFailed;
}

interface FormState {
  type: SignageContentType;
  title: string;
  body: string;
  url: string;
  durationSeconds: string;
  isActive: boolean;
  file: File | null;
}

const emptyForm: FormState = {
  type: 'Text',
  title: '',
  body: '',
  url: '',
  durationSeconds: '10',
  isActive: true,
  file: null
};

function showsBody(type: SignageContentType): boolean {
  return type === 'Text' || type === 'Slide';
}

function showsUrl(type: SignageContentType): boolean {
  return type === 'WebPage';
}

function showsFile(type: SignageContentType): boolean {
  return type === 'Image' || type === 'Video' || type === 'Slide' || type === 'Pdf';
}

export function SignageContentAdminPage() {
  const [contents, setContents] = useState<SignageContentSummary[] | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [statusMessage, setStatusMessage] = useState<string | null>(null);

  const [formOpen, setFormOpen] = useState(false);
  const [editingId, setEditingId] = useState<string | null>(null);
  const [form, setForm] = useState<FormState>(emptyForm);
  const [formError, setFormError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  useEffect(() => {
    void reload();
  }, []);

  async function reload() {
    try {
      setContents(await listSignageContents());
      setLoadError(null);
    } catch (caught) {
      setLoadError(messageOf(caught));
    }
  }

  function openCreate() {
    setEditingId(null);
    setForm(emptyForm);
    setFormError(null);
    setStatusMessage(null);
    setFormOpen(true);
  }

  function openEdit(content: SignageContentSummary) {
    setEditingId(content.id);
    setForm({
      type: content.type,
      title: content.title,
      body: content.body ?? '',
      url: content.url ?? '',
      durationSeconds: String(content.durationSeconds),
      isActive: content.isActive,
      file: null
    });
    setFormError(null);
    setStatusMessage(null);
    setFormOpen(true);
  }

  function closeForm() {
    setFormOpen(false);
    setEditingId(null);
    setForm(emptyForm);
    setFormError(null);
  }

  async function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setFormError(null);
    setStatusMessage(null);
    setSaving(true);

    const input: SignageContentInput = {
      type: form.type,
      title: form.title,
      body: showsBody(form.type) ? form.body : null,
      url: showsUrl(form.type) ? form.url : null,
      durationSeconds: Number(form.durationSeconds),
      isActive: form.isActive,
      file: form.file
    };

    try {
      if (editingId) {
        await updateSignageContent(editingId, input);
      } else {
        await createSignageContent(input);
      }

      closeForm();
      setStatusMessage(texts.signageContentSaved);
      await reload();
    } catch (caught) {
      setFormError(messageOf(caught));
    } finally {
      setSaving(false);
    }
  }

  async function handleDelete(content: SignageContentSummary) {
    setLoadError(null);
    setStatusMessage(null);
    try {
      await deleteSignageContent(content.id);
      setStatusMessage(texts.signageContentDeleted);
      await reload();
    } catch (caught) {
      setLoadError(messageOf(caught));
    }
  }

  async function handleMove(index: number, direction: -1 | 1) {
    if (contents === null) {
      return;
    }

    const target = index + direction;
    if (target < 0 || target >= contents.length) {
      return;
    }

    const ordered = [...contents];
    [ordered[index], ordered[target]] = [ordered[target], ordered[index]];

    setLoadError(null);
    setStatusMessage(null);
    try {
      setContents(await reorderSignageContents(ordered.map((content) => content.id)));
    } catch (caught) {
      setLoadError(messageOf(caught));
    }
  }

  function handleFileChange(event: ChangeEvent<HTMLInputElement>) {
    setForm((current) => ({ ...current, file: event.target.files?.[0] ?? null }));
  }

  return (
    <main className="ks-board-page">
      <PageHeader
        title={texts.signageContentTitle}
        description={texts.signageContentSubtitle}
        actions={
          <Button type="button" onClick={openCreate}>
            {texts.signageContentNew}
          </Button>
        }
      />

      {loadError && <Notice variant="error">{loadError}</Notice>}
      {statusMessage && <Notice variant="success">{statusMessage}</Notice>}

      {formOpen && (
        <section className="ks-panel" aria-labelledby="content-form-heading">
          <h2 id="content-form-heading" className="ks-board-section__title">
            {editingId ? texts.signageContentEdit : texts.signageContentNew}
          </h2>
          {formError && <Notice variant="error">{formError}</Notice>}
          <form onSubmit={handleSubmit} noValidate className="ks-form-grid">
            <div className="ks-field">
              <label className="ks-field__label" htmlFor="content-type">
                {texts.signageContentType}
              </label>
              <select
                id="content-type"
                className="ks-field__control"
                value={form.type}
                disabled={editingId !== null}
                onChange={(event) =>
                  setForm((current) => ({
                    ...current,
                    type: event.target.value as SignageContentType,
                    file: null
                  }))
                }
              >
                {contentTypeOptions.map((option) => (
                  <option key={option.value} value={option.value}>
                    {option.label}
                  </option>
                ))}
              </select>
            </div>

            <FormField
              id="content-title"
              label={texts.signageContentTitleField}
              value={form.title}
              required
              onChange={(value) => setForm((current) => ({ ...current, title: value }))}
            />

            {showsBody(form.type) && (
              <div className="ks-field--full">
                <FormField
                  id="content-body"
                  label={texts.signageContentBody}
                  value={form.body}
                  multiline
                  rows={4}
                  onChange={(value) => setForm((current) => ({ ...current, body: value }))}
                />
              </div>
            )}

            {showsUrl(form.type) && (
              <FormField
                id="content-url"
                label={texts.signageContentUrl}
                value={form.url}
                type="url"
                placeholder="https://"
                onChange={(value) => setForm((current) => ({ ...current, url: value }))}
              />
            )}

            {showsFile(form.type) && (
              <div className="ks-field ks-field--full">
                <label className="ks-field__label" htmlFor="content-file">
                  {texts.signageContentFile}
                </label>
                <input
                  id="content-file"
                  className="ks-field__control"
                  type="file"
                  accept={acceptByType[form.type]}
                  onChange={handleFileChange}
                />
                {editingId !== null && (
                  <p className="ks-field__hint">{texts.signageContentReplaceFileHint}</p>
                )}
              </div>
            )}

            <FormField
              id="content-duration"
              label={texts.signageContentDuration}
              value={form.durationSeconds}
              type="number"
              min={3}
              max={300}
              onChange={(value) =>
                setForm((current) => ({ ...current, durationSeconds: value }))
              }
            />

            <div className="ks-checkbox-field ks-field--full">
              <input
                id="content-active"
                type="checkbox"
                checked={form.isActive}
                onChange={(event) =>
                  setForm((current) => ({ ...current, isActive: event.target.checked }))
                }
              />
              <label className="ks-field__label" htmlFor="content-active">
                {texts.signageContentActiveField}
              </label>
            </div>

            <div className="ks-form-actions ks-field--full">
              <Button type="submit" disabled={saving}>
                {saving ? texts.signageContentSaving : texts.signageContentSave}
              </Button>
              <Button type="button" variant="secondary" onClick={closeForm} disabled={saving}>
                {texts.signageContentCancel}
              </Button>
            </div>
          </form>
        </section>
      )}

      {contents === null ? (
        !loadError && (
          <LiveMessage className="ks-field__hint">
            {texts.loading}
          </LiveMessage>
        )
      ) : contents.length === 0 ? (
        <div className="ks-empty-state">
          <p>{texts.signageContentEmpty}</p>
          <p className="ks-field__hint">{texts.signageContentEmptyHint}</p>
        </div>
      ) : (
        <table className="ks-schedule">
          <caption>{texts.signageContentTableCaption}</caption>
          <thead>
            <tr>
              <th scope="col">{texts.signageContentColumnOrder}</th>
              <th scope="col">{texts.signageContentColumnTitle}</th>
              <th scope="col">{texts.signageContentColumnType}</th>
              <th scope="col">{texts.signageContentColumnDuration}</th>
              <th scope="col">{texts.signageContentColumnStatus}</th>
              <th scope="col">{texts.signageContentColumnActions}</th>
            </tr>
          </thead>
          <tbody>
            {contents.map((content, index) => (
              <tr key={content.id} data-active={content.isActive ? 'true' : 'false'}>
                <td data-label={texts.signageContentColumnOrder} className="ks-schedule__order">
                  {content.sortOrder}
                </td>
                <td data-label={texts.signageContentColumnTitle} className="ks-schedule__title">
                  {content.title}
                </td>
                <td data-label={texts.signageContentColumnType}>{typeLabel(content.type)}</td>
                <td data-label={texts.signageContentColumnDuration}>{content.durationSeconds}</td>
                <td data-label={texts.signageContentColumnStatus}>
                  <StatusBadge tone={content.isActive ? 'active' : 'passive'}>
                    {content.isActive
                      ? texts.signageContentStatusActive
                      : texts.signageContentStatusPassive}
                  </StatusBadge>
                </td>
                <td data-label={texts.signageContentColumnActions}>
                  <div className="ks-schedule__actions">
                    <Button
                      type="button"
                      variant="secondary"
                      aria-label={`${texts.signageContentEdit}: ${content.title}`}
                      onClick={() => openEdit(content)}
                    >
                      {texts.signageContentEdit}
                    </Button>
                    <Button
                      type="button"
                      variant="danger"
                      aria-label={`${texts.signageContentDelete}: ${content.title}`}
                      onClick={() => void handleDelete(content)}
                    >
                      {texts.signageContentDelete}
                    </Button>
                    <Button
                      type="button"
                      variant="secondary"
                      aria-label={`${texts.signageContentMoveUp}: ${content.title}`}
                      disabled={index === 0}
                      onClick={() => void handleMove(index, -1)}
                    >
                      {texts.signageContentMoveUp}
                    </Button>
                    <Button
                      type="button"
                      variant="secondary"
                      aria-label={`${texts.signageContentMoveDown}: ${content.title}`}
                      disabled={index === contents.length - 1}
                      onClick={() => void handleMove(index, 1)}
                    >
                      {texts.signageContentMoveDown}
                    </Button>
                  </div>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </main>
  );
}
