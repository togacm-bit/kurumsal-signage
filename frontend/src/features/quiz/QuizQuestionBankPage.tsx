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
import { texts } from '../../shared/texts';

const LETTERS = ['A', 'B', 'C', 'D', 'E', 'F'];
const INITIAL_OPTION_COUNT = 4;
const MAX_OPTIONS = 6;
const DEFAULT_DURATION_SECONDS = 20;
const MAX_QUESTION_LENGTH = 500;
const MAX_OPTION_LENGTH = 200;
const MIN_DURATION_SECONDS = 5;
const MAX_DURATION_SECONDS = 120;

function letterAt(index: number): string {
  return LETTERS[index];
}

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
      <main
        style={{
          fontFamily: 'system-ui, sans-serif',
          maxWidth: '60rem',
          margin: '3rem auto',
          padding: '0 1rem',
          color: '#111827',
          boxSizing: 'border-box'
        }}
      >
        <h1>{texts.noPermissionTitle}</h1>
        <p>{texts.noPermissionMessage}</p>
      </main>
    );
  }

  const loading = questions === null;

  return (
    <main
      style={{
        fontFamily: 'system-ui, sans-serif',
        maxWidth: '60rem',
        margin: '3rem auto',
        padding: '0 1rem',
        color: '#111827',
        boxSizing: 'border-box'
      }}
    >
      <h1>{texts.quizTitle}</h1>
      <p>{texts.quizSubtitle}</p>

      {loading ? (
        <p role="status">{texts.loading}</p>
      ) : (
        <>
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

          {deleteError && (
            <p role="alert" style={{ color: '#991b1b', fontWeight: 600 }}>
              {deleteError}
            </p>
          )}

          {editorMode === 'closed' && (
            <p>
              <button type="button" onClick={openCreate}>
                {texts.quizNewQuestion}
              </button>
            </p>
          )}

          {editorMode !== 'closed' && (
            <section aria-labelledby="quiz-editor-heading">
              <h2 id="quiz-editor-heading">
                {editorMode === 'edit' ? texts.quizEditQuestion : texts.quizNewQuestion}
              </h2>
              {formError && (
                <p role="alert" style={{ color: '#991b1b', fontWeight: 600 }}>
                  {formError}
                </p>
              )}
              <form onSubmit={handleSave} noValidate>
                <p>
                  <label htmlFor="quiz-question-text">{texts.quizQuestionText}</label>
                  <br />
                  <textarea
                    id="quiz-question-text"
                    rows={3}
                    maxLength={MAX_QUESTION_LENGTH}
                    value={form.text}
                    style={{ width: '100%', boxSizing: 'border-box' }}
                    onChange={(event) =>
                      setForm((previous) => ({ ...previous, text: event.target.value }))
                    }
                  />
                </p>

                <fieldset
                  style={{
                    border: '1px solid #d1d5db',
                    borderRadius: '0.5rem',
                    padding: '0.75rem',
                    minWidth: 0
                  }}
                >
                  <legend>{texts.quizOptionsLegend}</legend>
                  {form.options.map((option, index) => {
                    const letter = letterAt(index);
                    return (
                      <div key={letter} style={{ marginBottom: '0.5rem' }}>
                        <label htmlFor={`quiz-option-${letter}`}>
                          {texts.quizOptionLabelPrefix}
                          {letter}
                        </label>
                        <br />
                        <input
                          id={`quiz-option-${letter}`}
                          type="text"
                          maxLength={MAX_OPTION_LENGTH}
                          value={option}
                          style={{ width: '100%', boxSizing: 'border-box' }}
                          onChange={(event) => updateOption(index, event.target.value)}
                        />
                      </div>
                    );
                  })}
                  <button
                    type="button"
                    onClick={addOption}
                    disabled={form.options.length >= MAX_OPTIONS}
                  >
                    {texts.quizAddOption}
                  </button>
                </fieldset>

                <fieldset
                  style={{
                    border: '1px solid #d1d5db',
                    borderRadius: '0.5rem',
                    padding: '0.75rem',
                    marginTop: '0.75rem'
                  }}
                >
                  <legend>{texts.quizCorrectAnswerLegend}</legend>
                  {form.options.map((option, index) => {
                    const letter = letterAt(index);
                    return (
                      <label
                        key={letter}
                        htmlFor={`quiz-correct-${letter}`}
                        style={{ display: 'inline-block', marginRight: '1rem' }}
                      >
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
                        />{' '}
                        {letter}
                      </label>
                    );
                  })}
                </fieldset>

                <p>
                  <label htmlFor="quiz-duration">{texts.quizDuration}</label>
                  <br />
                  <input
                    id="quiz-duration"
                    type="text"
                    inputMode="numeric"
                    aria-describedby="quiz-duration-hint"
                    value={form.duration}
                    onChange={(event) =>
                      setForm((previous) => ({ ...previous, duration: event.target.value }))
                    }
                  />
                  <br />
                  <small id="quiz-duration-hint">{texts.quizDurationHint}</small>
                </p>

                <p>
                  <button
                    type="submit"
                    disabled={saving}
                    style={{ marginRight: '0.5rem' }}
                  >
                    {saving ? texts.quizSaving : texts.quizSave}
                  </button>
                  <button type="button" onClick={closeEditor} disabled={saving}>
                    {texts.quizCancel}
                  </button>
                </p>
              </form>
            </section>
          )}

          <section aria-labelledby="quiz-list-heading">
            <h2 id="quiz-list-heading">{texts.quizListHeading}</h2>
            {!loadError && questions.length === 0 && <p>{texts.quizEmpty}</p>}
            {questions.length > 0 && (
              <div style={{ overflowX: 'auto', maxWidth: '100%' }}>
                <table style={{ borderCollapse: 'collapse', width: '100%' }}>
                  <thead>
                    <tr>
                      <th style={{ textAlign: 'left' }}>{texts.quizColumnQuestion}</th>
                      <th style={{ textAlign: 'left' }}>{texts.quizColumnOptionCount}</th>
                      <th style={{ textAlign: 'left' }}>{texts.quizColumnCorrectAnswer}</th>
                      <th style={{ textAlign: 'left' }}>{texts.quizColumnDuration}</th>
                      <th style={{ textAlign: 'left' }}>{texts.quizColumnActions}</th>
                    </tr>
                  </thead>
                  <tbody>
                    {questions.map((question) => (
                      <tr key={question.id}>
                        <td
                          style={{
                            overflowWrap: 'anywhere',
                            paddingRight: '0.75rem',
                            verticalAlign: 'top'
                          }}
                        >
                          {question.text}
                        </td>
                        <td style={{ verticalAlign: 'top' }}>{question.options.length}</td>
                        <td style={{ verticalAlign: 'top' }}>{question.correctAnswer}</td>
                        <td style={{ verticalAlign: 'top' }}>{question.durationSeconds}</td>
                        <td style={{ verticalAlign: 'top' }}>
                          {confirmDeleteId === question.id ? (
                            <div>
                              <p style={{ margin: '0 0 0.25rem' }}>
                                {texts.quizConfirmDelete}
                              </p>
                              <button
                                type="button"
                                onClick={() => void handleDelete(question.id)}
                                disabled={deletingId === question.id}
                                style={{ marginRight: '0.5rem' }}
                              >
                                {deletingId === question.id
                                  ? texts.quizDeleting
                                  : texts.quizConfirmDeleteYes}
                              </button>
                              <button
                                type="button"
                                onClick={() => setConfirmDeleteId(null)}
                                disabled={deletingId === question.id}
                              >
                                {texts.quizCancel}
                              </button>
                            </div>
                          ) : (
                            <div>
                              <button
                                type="button"
                                onClick={() => openEdit(question)}
                                disabled={deletingId === question.id}
                                style={{ marginRight: '0.5rem' }}
                              >
                                {texts.quizEdit}
                              </button>
                              <button
                                type="button"
                                onClick={() => {
                                  setDeleteError(null);
                                  setConfirmDeleteId(question.id);
                                }}
                                disabled={deletingId === question.id}
                              >
                                {texts.quizDelete}
                              </button>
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

          <section
            aria-labelledby="quiz-excel-heading"
            style={{
              marginTop: '2rem',
              borderTop: '1px solid #e5e7eb',
              paddingTop: '1rem'
            }}
          >
            <h2 id="quiz-excel-heading">{texts.quizExcelHeading}</h2>
            <p>{texts.quizExcelHint}</p>
            {templateError && (
              <p role="alert" style={{ color: '#991b1b', fontWeight: 600 }}>
                {templateError}
              </p>
            )}
            <p>
              <button
                type="button"
                onClick={() => void handleTemplateDownload()}
                disabled={templateBusy}
              >
                {templateBusy ? texts.quizTemplateDownloading : texts.quizTemplateButton}
              </button>
            </p>
            <form onSubmit={handleImport} noValidate>
              <p>
                <label htmlFor="quiz-import-file">{texts.quizImportFileLabel}</label>
                <br />
                <input
                  id="quiz-import-file"
                  ref={fileInputRef}
                  type="file"
                  accept=".xlsx,application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
                  disabled={importing}
                  onChange={handleFileChange}
                />
              </p>
              <p>
                <button type="submit" disabled={importing}>
                  {importing ? texts.quizImporting : texts.quizImportButton}
                </button>
              </p>
            </form>
            {importError && (
              <div
                role="alert"
                style={{ color: '#991b1b', fontWeight: 600, overflowWrap: 'anywhere' }}
              >
                <p style={{ margin: '0.25rem 0' }}>{importError.message}</p>
                {importError.rowErrors.length > 0 && (
                  <>
                    <p style={{ margin: '0.5rem 0 0.25rem' }}>
                      {texts.quizImportRowErrorsHeading}
                    </p>
                    <ul style={{ margin: 0, paddingLeft: '1.25rem', fontWeight: 400 }}>
                      {importError.rowErrors.map((rowError) => (
                        <li key={rowError.rowNumber} style={{ overflowWrap: 'anywhere' }}>
                          {texts.quizImportRowLabelPrefix}
                          {rowError.rowNumber}: {rowError.messages.join(' ')}
                        </li>
                      ))}
                    </ul>
                  </>
                )}
              </div>
            )}
          </section>
        </>
      )}
    </main>
  );
}
