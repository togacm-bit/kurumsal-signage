import {
  useCallback,
  useEffect,
  useRef,
  useState,
  type ChangeEvent,
  type FormEvent
} from 'react';
import {
  ApiError,
  createQuizQuestion,
  deleteQuizQuestion,
  downloadQuizTemplate,
  importQuizQuestions,
  listQuizQuestions,
  updateQuizQuestion,
  type QuizImportRowError,
  type QuizQuestion,
  type QuizQuestionInput
} from '../../shared/api/client';
import { Button, FormField, LiveMessage, Notice, PageHeader } from '../../shared/ui';
import { LETTERS, letterAt } from '../../shared/quizFormat';
import { texts } from '../../shared/texts';

const INITIAL_OPTION_COUNT = 4;
const MAX_OPTIONS = 6;
const DEFAULT_DURATION_SECONDS = 20;
const MAX_QUESTION_LENGTH = 500;
const MAX_OPTION_LENGTH = 200;
const MIN_DURATION_SECONDS = 5;
const MAX_DURATION_SECONDS = 120;

function messageOf(error: unknown): string {
  return error instanceof ApiError && error.title ? error.title : texts.requestFailed;
}

interface FormValues {
  text: string;
  options: string[];
  correctAnswer: string;
  duration: string;
}

function emptyForm(): FormValues {
  return {
    text: '',
    options: Array.from({ length: INITIAL_OPTION_COUNT }, () => ''),
    correctAnswer: '',
    duration: ''
  };
}

function formFromQuestion(question: QuizQuestion): FormValues {
  const count = Math.min(
    MAX_OPTIONS,
    Math.max(INITIAL_OPTION_COUNT, question.options.length)
  );
  return {
    text: question.text,
    options: Array.from({ length: count }, (_, index) => question.options[index] ?? ''),
    correctAnswer: question.correctAnswer,
    duration: String(question.durationSeconds)
  };
}

function validateForm(
  values: FormValues
): { input: QuizQuestionInput } | { error: string } {
  const textValue = values.text.trim();
  if (textValue === '') {
    return { error: texts.quizQuestionRequired };
  }

  if (textValue.length > MAX_QUESTION_LENGTH) {
    return { error: texts.quizQuestionTooLong };
  }

  const trimmedOptions = values.options.map((option) => option.trim());
  let lastFilled = -1;
  for (let index = 0; index < trimmedOptions.length; index += 1) {
    if (trimmedOptions[index] !== '') {
      lastFilled = index;
    }
  }

  for (let index = 0; index < lastFilled; index += 1) {
    if (trimmedOptions[index] === '') {
      return { error: texts.quizOptionsGap };
    }
  }

  const filledOptions = trimmedOptions.slice(0, lastFilled + 1);
  if (filledOptions.length < 2 || filledOptions.length > MAX_OPTIONS) {
    return { error: texts.quizOptionsRequired };
  }

  if (filledOptions.some((option) => option.length > MAX_OPTION_LENGTH)) {
    return { error: texts.quizOptionTooLong };
  }

  const correctIndex = LETTERS.indexOf(values.correctAnswer);
  if (correctIndex < 0 || correctIndex >= filledOptions.length) {
    return { error: texts.quizCorrectAnswerRequired };
  }

  const rawDuration = values.duration.trim();
  let durationSeconds: number;
  if (rawDuration === '') {
    durationSeconds = DEFAULT_DURATION_SECONDS;
  } else {
    if (!/^\d+$/.test(rawDuration)) {
      return { error: texts.quizDurationInvalid };
    }

    const parsed = Number(rawDuration);
    if (parsed < MIN_DURATION_SECONDS || parsed > MAX_DURATION_SECONDS) {
      return { error: texts.quizDurationInvalid };
    }

    durationSeconds = parsed;
  }

  return {
    input: {
      text: textValue,
      options: filledOptions,
      correctAnswer: values.correctAnswer,
      durationSeconds
    }
  };
}

interface ImportErrorState {
  message: string;
  rowErrors: QuizImportRowError[];
}

export function QuizQuestionBankPage() {
  const [questions, setQuestions] = useState<QuizQuestion[] | null>(null);
  const [loadError, setLoadError] = useState<string | null>(null);
  const [forbidden, setForbidden] = useState(false);
  const [statusMessage, setStatusMessage] = useState<string | null>(null);

  const [editorMode, setEditorMode] = useState<'closed' | 'create' | 'edit'>('closed');
  const [editingId, setEditingId] = useState<string | null>(null);
  const [form, setForm] = useState<FormValues>(emptyForm);
  const [formError, setFormError] = useState<string | null>(null);
  const [saving, setSaving] = useState(false);

  const [confirmDeleteId, setConfirmDeleteId] = useState<string | null>(null);
  const [deletingId, setDeletingId] = useState<string | null>(null);
  const [deleteError, setDeleteError] = useState<string | null>(null);

  const [selectedFile, setSelectedFile] = useState<File | null>(null);
  const [importing, setImporting] = useState(false);
  const [importError, setImportError] = useState<ImportErrorState | null>(null);
  const [templateBusy, setTemplateBusy] = useState(false);
  const [templateError, setTemplateError] = useState<string | null>(null);
  const fileInputRef = useRef<HTMLInputElement | null>(null);

  useEffect(() => {
    let cancelled = false;

    void (async () => {
      try {
        const list = await listQuizQuestions();
        if (!cancelled) {
          setQuestions(list);
          setLoadError(null);
        }
      } catch (caught) {
        if (cancelled) {
          return;
        }

        if (caught instanceof ApiError && caught.status === 403) {
          setForbidden(true);
          setQuestions([]);
          return;
        }

        setLoadError(messageOf(caught));
        setQuestions([]);
      }
    })();

    return () => {
      cancelled = true;
    };
  }, []);

  const refreshList = useCallback(async () => {
    try {
      const list = await listQuizQuestions();
      setQuestions(list);
      setLoadError(null);
    } catch (caught) {
      if (caught instanceof ApiError && caught.status === 403) {
        setForbidden(true);
        return;
      }

      setLoadError(messageOf(caught));
    }
  }, []);

  function closeEditor() {
    setEditorMode('closed');
    setEditingId(null);
    setForm(emptyForm());
    setFormError(null);
  }

  function openCreate() {
    setEditorMode('create');
    setEditingId(null);
    setForm(emptyForm());
    setFormError(null);
    setStatusMessage(null);
    setConfirmDeleteId(null);
  }

  function openEdit(question: QuizQuestion) {
    setEditorMode('edit');
    setEditingId(question.id);
    setForm(formFromQuestion(question));
    setFormError(null);
    setStatusMessage(null);
    setConfirmDeleteId(null);
  }

  function updateOption(index: number, value: string) {
    setForm((previous) => ({
      ...previous,
      options: previous.options.map((option, optionIndex) =>
        optionIndex === index ? value : option
      )
    }));
  }

  function addOption() {
    setForm((previous) =>
      previous.options.length >= MAX_OPTIONS
        ? previous
        : { ...previous, options: [...previous.options, ''] }
    );
  }

  async function handleSave(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setFormError(null);
    setStatusMessage(null);

    const validation = validateForm(form);
    if ('error' in validation) {
      setFormError(validation.error);
      return;
    }

    setSaving(true);
    try {
      if (editorMode === 'edit' && editingId) {
        await updateQuizQuestion(editingId, validation.input);
        setStatusMessage(texts.quizUpdatedStatus);
      } else {
        await createQuizQuestion(validation.input);
        setStatusMessage(texts.quizCreatedStatus);
      }

      closeEditor();
      await refreshList();
    } catch (caught) {
      setFormError(messageOf(caught));
    } finally {
      setSaving(false);
    }
  }

  async function handleDelete(id: string) {
    setDeleteError(null);
    setStatusMessage(null);
    setDeletingId(id);

    try {
      await deleteQuizQuestion(id);
      setConfirmDeleteId(null);
      if (editingId === id) {
        closeEditor();
      }

      setStatusMessage(texts.quizDeletedStatus);
      await refreshList();
    } catch (caught) {
      setDeleteError(messageOf(caught));
    } finally {
      setDeletingId(null);
    }
  }

  async function handleTemplateDownload() {
    setTemplateError(null);
    setTemplateBusy(true);

    try {
      const blob = await downloadQuizTemplate();
      const url = URL.createObjectURL(blob);
      const link = document.createElement('a');
      link.href = url;
      link.download = texts.quizTemplateFileName;
      document.body.appendChild(link);
      link.click();
      link.remove();
      URL.revokeObjectURL(url);
    } catch (caught) {
      setTemplateError(
        caught instanceof ApiError && caught.title ? caught.title : texts.quizTemplateError
      );
    } finally {
      setTemplateBusy(false);
    }
  }

  function handleFileChange(event: ChangeEvent<HTMLInputElement>) {
    setSelectedFile(event.target.files?.[0] ?? null);
    setImportError(null);
  }

  async function handleImport(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setImportError(null);
    setStatusMessage(null);

    if (!selectedFile) {
      setImportError({ message: texts.quizFileRequired, rowErrors: [] });
      return;
    }

    setImporting(true);
    try {
      const result = await importQuizQuestions(selectedFile);
      setSelectedFile(null);
      if (fileInputRef.current) {
        fileInputRef.current.value = '';
      }

      setStatusMessage(
        texts.quizImportSuccess.replace('{count}', String(result.importedCount))
      );
      await refreshList();
    } catch (caught) {
      if (caught instanceof ApiError) {
        setImportError({
          message: caught.title || texts.requestFailed,
          rowErrors: caught.errors
        });
      } else {
        setImportError({ message: texts.requestFailed, rowErrors: [] });
      }
    } finally {
      setImporting(false);
    }
  }

  if (forbidden) {
    return (
      <main className="ks-board-page">
        <PageHeader title={texts.noPermissionTitle} description={texts.noPermissionMessage} />
      </main>
    );
  }

  const loading = questions === null;

  return (
    <main className="ks-board-page">
      <PageHeader
        title={texts.quizTitle}
        description={texts.quizSubtitle}
        actions={
          editorMode === 'closed' ? (
            <Button type="button" variant="primary" onClick={openCreate}>
              {texts.quizNewQuestion}
            </Button>
          ) : undefined
        }
      />

      {loading ? (
        <LiveMessage>{texts.loading}</LiveMessage>
      ) : (
        <>
          {loadError && <Notice variant="error">{loadError}</Notice>}

          {statusMessage && <Notice variant="success">{statusMessage}</Notice>}

          {deleteError && <Notice variant="error">{deleteError}</Notice>}

          {editorMode !== 'closed' && (
            <section className="ks-panel" aria-labelledby="quiz-editor-heading">
              <h2 id="quiz-editor-heading" className="ks-board-section__title">
                {editorMode === 'edit' ? texts.quizEditQuestion : texts.quizNewQuestion}
              </h2>
              {formError && <Notice variant="error">{formError}</Notice>}
              <form onSubmit={handleSave} noValidate className="ks-form-grid">
                <div className="ks-field--full">
                  <FormField
                    id="quiz-question-text"
                    label={texts.quizQuestionText}
                    value={form.text}
                    onChange={(value) => setForm((previous) => ({ ...previous, text: value }))}
                    multiline
                    rows={3}
                    maxLength={MAX_QUESTION_LENGTH}
                  />
                </div>

                <fieldset className="ks-fieldset ks-field--full">
                  <legend className="ks-board-section__title">{texts.quizOptionsLegend}</legend>
                  {form.options.map((option, index) => {
                    const letter = letterAt(index);
                    return (
                      <FormField
                        key={letter}
                        id={`quiz-option-${letter}`}
                        label={`${texts.quizOptionLabelPrefix}${letter}`}
                        value={option}
                        onChange={(value) => updateOption(index, value)}
                        maxLength={MAX_OPTION_LENGTH}
                      />
                    );
                  })}
                  <div className="ks-form-actions">
                    <Button
                      type="button"
                      variant="secondary"
                      onClick={addOption}
                      disabled={form.options.length >= MAX_OPTIONS}
                    >
                      {texts.quizAddOption}
                    </Button>
                  </div>
                </fieldset>

                <fieldset className="ks-fieldset ks-field--full">
                  <legend className="ks-board-section__title">
                    {texts.quizCorrectAnswerLegend}
                  </legend>
                  <div className="ks-checkbox-list">
                    {form.options.map((option, index) => {
                      const letter = letterAt(index);
                      return (
                        <label key={letter} htmlFor={`quiz-correct-${letter}`} className="ks-checkbox-row">
                          <input
                            id={`quiz-correct-${letter}`}
                            type="radio"
                            name="quiz-correct-answer"
                            value={letter}
                            checked={form.correctAnswer === letter}
                            disabled={option.trim() === ''}
                            onChange={() =>
                              setForm((previous) => ({ ...previous, correctAnswer: letter }))
                            }
                          />
                          <span>{letter}</span>
                        </label>
                      );
                    })}
                  </div>
                </fieldset>

                <FormField
                  id="quiz-duration"
                  label={texts.quizDuration}
                  value={form.duration}
                  onChange={(value) => setForm((previous) => ({ ...previous, duration: value }))}
                  inputMode="numeric"
                  hint={texts.quizDurationHint}
                />

                <div className="ks-form-actions ks-field--full">
                  <Button type="submit" variant="primary" disabled={saving}>
                    {saving ? texts.quizSaving : texts.quizSave}
                  </Button>
                  <Button type="button" variant="secondary" onClick={closeEditor} disabled={saving}>
                    {texts.quizCancel}
                  </Button>
                </div>
              </form>
            </section>
          )}

          <section className="ks-panel" aria-labelledby="quiz-list-heading">
            <h2 id="quiz-list-heading" className="ks-board-section__title">
              {texts.quizListHeading}
            </h2>
            {!loadError && questions.length === 0 && (
              <div className="ks-empty-state">
                <p>{texts.quizEmpty}</p>
              </div>
            )}
            {questions.length > 0 && (
              <div style={{ overflowX: 'auto' }}>
                <table className="ks-schedule">
                  <caption>{texts.quizBankTableCaption}</caption>
                  <thead>
                    <tr>
                      <th scope="col">{texts.quizColumnQuestion}</th>
                      <th scope="col">{texts.quizColumnOptionCount}</th>
                      <th scope="col">{texts.quizColumnCorrectAnswer}</th>
                      <th scope="col">{texts.quizColumnDuration}</th>
                      <th scope="col">{texts.quizColumnActions}</th>
                    </tr>
                  </thead>
                  <tbody>
                    {questions.map((question) => (
                      <tr key={question.id}>
                        <td
                          data-label={texts.quizColumnQuestion}
                          style={{ overflowWrap: 'anywhere' }}
                        >
                          {question.text}
                        </td>
                        <td data-label={texts.quizColumnOptionCount}>{question.options.length}</td>
                        <td data-label={texts.quizColumnCorrectAnswer}>{question.correctAnswer}</td>
                        <td data-label={texts.quizColumnDuration}>{question.durationSeconds}</td>
                        <td data-label={texts.quizColumnActions}>
                          {confirmDeleteId === question.id ? (
                            <div>
                              <p>{texts.quizConfirmDelete}</p>
                              <div className="ks-schedule__actions">
                                <Button
                                  type="button"
                                  variant="danger"
                                  onClick={() => void handleDelete(question.id)}
                                  disabled={deletingId === question.id}
                                >
                                  {deletingId === question.id
                                    ? texts.quizDeleting
                                    : texts.quizConfirmDeleteYes}
                                </Button>
                                <Button
                                  type="button"
                                  variant="secondary"
                                  onClick={() => setConfirmDeleteId(null)}
                                  disabled={deletingId === question.id}
                                >
                                  {texts.quizCancel}
                                </Button>
                              </div>
                            </div>
                          ) : (
                            <div className="ks-schedule__actions">
                              <Button
                                type="button"
                                variant="secondary"
                                onClick={() => openEdit(question)}
                                disabled={deletingId === question.id}
                              >
                                {texts.quizEdit}
                              </Button>
                              <Button
                                type="button"
                                variant="danger"
                                onClick={() => {
                                  setDeleteError(null);
                                  setConfirmDeleteId(question.id);
                                }}
                                disabled={deletingId === question.id}
                              >
                                {texts.quizDelete}
                              </Button>
                            </div>
                          )}
                        </td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
            )}
          </section>

          <section className="ks-panel" aria-labelledby="quiz-excel-heading">
            <h2 id="quiz-excel-heading" className="ks-board-section__title">
              {texts.quizExcelHeading}
            </h2>
            <p>{texts.quizExcelHint}</p>
            {templateError && <Notice variant="error">{templateError}</Notice>}
            <div className="ks-form-actions">
              <Button
                type="button"
                variant="secondary"
                onClick={() => void handleTemplateDownload()}
                disabled={templateBusy}
              >
                {templateBusy ? texts.quizTemplateDownloading : texts.quizTemplateButton}
              </Button>
            </div>
            <form onSubmit={handleImport} noValidate>
              <div className="ks-field">
                <label className="ks-field__label" htmlFor="quiz-import-file">
                  {texts.quizImportFileLabel}
                </label>
                <input
                  id="quiz-import-file"
                  ref={fileInputRef}
                  className="ks-field__control"
                  type="file"
                  accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
                  disabled={importing}
                  onChange={handleFileChange}
                />
              </div>
              <div className="ks-form-actions">
                <Button type="submit" variant="primary" disabled={importing}>
                  {importing ? texts.quizImporting : texts.quizImportButton}
                </Button>
              </div>
            </form>
            {importError && (
              <LiveMessage
                tone="alert"
                as="div"
                className="ks-notice ks-notice--error ks-import-errors"
                style={{ overflowWrap: 'anywhere' }}
              >
                <p>{importError.message}</p>
                {importError.rowErrors.length > 0 && (
                  <>
                    <p>{texts.quizImportRowErrorsHeading}</p>
                    <ul>
                      {importError.rowErrors.map((rowError) => (
                        <li key={rowError.rowNumber} style={{ overflowWrap: 'anywhere' }}>
                          {texts.quizImportRowLabelPrefix}
                          {rowError.rowNumber}: {rowError.messages.join(' ')}
                        </li>
                      ))}
                    </ul>
                  </>
                )}
              </LiveMessage>
            )}
          </section>
        </>
      )}
    </main>
  );
}
