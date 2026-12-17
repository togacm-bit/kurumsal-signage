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
    <main style={{ fontFamily: 'system-ui, sans-serif', maxWidth: '64rem', margin: '3rem auto', padding: '0 1rem' }}>
      <h1>{texts.signageContentTitle}</h1>
      <p>{texts.signageContentSubtitle}</p>

      {loadError && (
        <p role="alert" style={{ color: '#991b1b', fontWeight: 600 }}>
          {loadError}
        </p>
      )}

      {statusMessage && (
        <p role="status" style={{ color: '#166534', fontWeight: 600 }}>
          {statusMessage}
        </p>
      )}

      <p>
        <button type="button" onClick={openCreate}>
          {texts.signageContentNew}
        </button>
      </p>

      {formOpen && (
        <section aria-labelledby="content-form-heading" style={{ marginBottom: '2rem' }}>
          <h2 id="content-form-heading">
            {editingId ? texts.signageContentEdit : texts.signageContentNew}
          </h2>
          {formError && (
            <p role="alert" style={{ color: '#991b1b', fontWeight: 600 }}>
              {formError}
            </p>
          )}
          <form onSubmit={handleSubmit} noValidate>
            <p>
              <label htmlFor="content-type">{texts.signageContentType}</label>{' '}
              <select
                id="content-type"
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
            </p>

            <p>
              <label htmlFor="content-title">{texts.signageContentTitleField}</label>{' '}
              <input
                id="content-title"
                value={form.title}
                required
                onChange={(event) =>
                  setForm((current) => ({ ...current, title: event.target.value }))
                }
              />
            </p>

            {showsBody(form.type) && (
              <p>
                <label htmlFor="content-body">{texts.signageContentBody}</label>{' '}
                <textarea
                  id="content-body"
                  rows={4}
                  value={form.body}
                  onChange={(event) =>
                    setForm((current) => ({ ...current, body: event.target.value }))
                  }
                />
              </p>
            )}

            {showsUrl(form.type) && (
              <p>
                <label htmlFor="content-url">{texts.signageContentUrl}</label>{' '}
                <input
                  id="content-url"
                  type="url"
                  value={form.url}
                  placeholder="https://"
                  onChange={(event) =>
                    setForm((current) => ({ ...current, url: event.target.value }))
                  }
                />
              </p>
            )}

            {showsFile(form.type) && (
              <p>
                <label htmlFor="content-file">{texts.signageContentFile}</label>{' '}
                <input
                  id="content-file"
                  type="file"
                  accept={acceptByType[form.type]}
                  onChange={handleFileChange}
                />
                {editingId !== null && (
                  <span> {texts.signageContentReplaceFileHint}</span>
                )}
              </p>
            )}

            <p>
              <label htmlFor="content-duration">{texts.signageContentDuration}</label>{' '}
              <input
                id="content-duration"
                type="number"
                min={3}
                max={300}
                value={form.durationSeconds}
                onChange={(event) =>
                  setForm((current) => ({ ...current, durationSeconds: event.target.value }))
                }
              />
            </p>

            <p>
              <input
                id="content-active"
                type="checkbox"
                checked={form.isActive}
                onChange={(event) =>
                  setForm((current) => ({ ...current, isActive: event.target.checked }))
                }
              />{' '}
              <label htmlFor="content-active">{texts.signageContentActiveField}</label>
            </p>

            <button type="submit" disabled={saving}>
              {saving ? texts.signageContentSaving : texts.signageContentSave}
            </button>{' '}
            <button type="button" onClick={closeForm} disabled={saving}>
              {texts.signageContentCancel}
            </button>
          </form>
        </section>
      )}

      {contents === null ? (
        !loadError && <p role="status">{texts.loading}</p>
      ) : contents.length === 0 ? (
        <p>{texts.signageContentEmpty}</p>
      ) : (
        <table>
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
              <tr key={content.id}>
                <td>{content.sortOrder}</td>
                <td>{content.title}</td>
                <td>{typeLabel(content.type)}</td>
                <td>{content.durationSeconds}</td>
                <td>
                  {content.isActive
                    ? texts.signageContentStatusActive
                    : texts.signageContentStatusPassive}
                </td>
                <td>
                  <button
                    type="button"
                    aria-label={`${texts.signageContentEdit}: ${content.title}`}
                    onClick={() => openEdit(content)}
                  >
                    {texts.signageContentEdit}
                  </button>{' '}
                  <button
                    type="button"
                    aria-label={`${texts.signageContentDelete}: ${content.title}`}
                    onClick={() => void handleDelete(content)}
                  >
                    {texts.signageContentDelete}
                  </button>{' '}
                  <button
                    type="button"
                    aria-label={`${texts.signageContentMoveUp}: ${content.title}`}
                    disabled={index === 0}
                    onClick={() => void handleMove(index, -1)}
                  >
                    {texts.signageContentMoveUp}
                  </button>{' '}
                  <button
                    type="button"
                    aria-label={`${texts.signageContentMoveDown}: ${content.title}`}
                    disabled={index === contents.length - 1}
                    onClick={() => void handleMove(index, 1)}
                  >
                    {texts.signageContentMoveDown}
                  </button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </main>
  );
}
