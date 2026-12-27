import { useEffect, useState, type FormEvent } from 'react';
import { useSearchParams } from 'react-router-dom';
import { ApiError, fetchAuditLogs, type AuditLogPage as AuditLogPageData } from '../../shared/api/client';
import { texts } from '../../shared/texts';
import { LiveMessage } from '../../shared/ui';
import { formatIstanbulDateTime, formatPageRange } from './auditLogFormat';

const actionOptions = [
  { value: 'quiz_report_view', label: texts.auditLogActionQuizView },
  { value: 'quiz_report_export', label: texts.auditLogActionQuizExport },
  { value: 'training_report_view', label: texts.auditLogActionTrainingView },
  { value: 'training_report_export', label: texts.auditLogActionTrainingExport }
];

const entityTypeOptions = [
  { value: 'QuizLiveSession', label: texts.auditLogEntityQuizLiveSession },
  { value: 'TrainingSession', label: texts.auditLogEntityTrainingSession }
];

const cellStyle = { textAlign: 'left' as const, padding: '0.5rem', borderBottom: '1px solid var(--ks-color-border-hairline)', verticalAlign: 'top' as const, overflowWrap: 'anywhere' as const };

function messageOf(error: unknown): string {
  return error instanceof ApiError && error.status < 500 && error.title
    ? error.title
    : texts.auditLogLoadError;
}

/**
 * Denetim kaydı görüntüleme ekranı (spec 0016 R-1..R-7): yalnız `Yönetici`; salt-okunur.
 * Filtreler ve sayfa adres çubuğunda korunur (`useSearchParams`); URL tek doğruluk kaynağıdır.
 */
export function AuditLogPage() {
  const [searchParams, setSearchParams] = useSearchParams();
  const [action, setAction] = useState('');
  const [entityType, setEntityType] = useState('');
  const [from, setFrom] = useState('');
  const [to, setTo] = useState('');

  const [result, setResult] = useState<AuditLogPageData | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [forbidden, setForbidden] = useState(false);

  // URL değişince (uygula, temizle, sayfalama, doğrudan bağlantı) form alanları URL'e eşitlenir.
  useEffect(() => {
    setAction(searchParams.get('action') ?? '');
    setEntityType(searchParams.get('entityType') ?? '');
    setFrom(searchParams.get('from') ?? '');
    setTo(searchParams.get('to') ?? '');
  }, [searchParams]);

  useEffect(() => {
    let cancelled = false;
    setLoading(true);
    setError(null);

    const rawPage = searchParams.get('page');
    const page = rawPage === null ? undefined : Number(rawPage);

    void (async () => {
      try {
        const response = await fetchAuditLogs({
          page,
          action: searchParams.get('action') ?? undefined,
          entityType: searchParams.get('entityType') ?? undefined,
          from: searchParams.get('from') ?? undefined,
          to: searchParams.get('to') ?? undefined
        });
        if (!cancelled) {
          setResult(response);
          setLoading(false);
        }
      } catch (caught) {
        if (cancelled) {
          return;
        }

        if (caught instanceof ApiError && caught.status === 403) {
          setForbidden(true);
          setResult(null);
          setLoading(false);
          return;
        }

        setResult(null);
        setError(messageOf(caught));
        setLoading(false);
      }
    })();

    return () => {
      cancelled = true;
    };
  }, [searchParams]);

  function handleApply(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    const next = new URLSearchParams();
    if (action) {
      next.set('action', action);
    }
    if (entityType) {
      next.set('entityType', entityType);
    }
    if (from) {
      next.set('from', from);
    }
    if (to) {
      next.set('to', to);
    }
    next.set('page', '1');
    setSearchParams(next);
  }

  function handleClear() {
    setAction('');
    setEntityType('');
    setFrom('');
    setTo('');
    setSearchParams(new URLSearchParams());
  }

  function goToPage(target: number) {
    const next = new URLSearchParams(searchParams);
    next.set('page', String(target));
    setSearchParams(next);
  }

  if (forbidden) {
    return (
      <main style={{ fontFamily: 'var(--ks-font-family)', maxWidth: '72rem', margin: '3rem auto', padding: '0 1rem' }}>
        <h1>{texts.noPermissionTitle}</h1>
        <p>{texts.noPermissionMessage}</p>
      </main>
    );
  }

  const hasActiveFilters = ['action', 'entityType', 'from', 'to'].some((key) => searchParams.has(key));

  return (
    <main style={{ fontFamily: 'var(--ks-font-family)', maxWidth: '72rem', margin: '3rem auto', padding: '0 1rem' }}>
      <h1>{texts.auditLogsTitle}</h1>
      <p>{texts.auditLogsSubtitle}</p>

      <form onSubmit={handleApply} noValidate aria-label={texts.auditLogsTitle}>
        <p>
          <label htmlFor="audit-action">{texts.auditLogFilterAction}</label>{' '}
          <select id="audit-action" value={action} onChange={(event) => setAction(event.target.value)}>
            <option value="">{texts.auditLogFilterAll}</option>
            {actionOptions.map((option) => (
              <option key={option.value} value={option.value}>
                {option.label}
              </option>
            ))}
          </select>
        </p>
        <p>
          <label htmlFor="audit-entity-type">{texts.auditLogFilterEntityType}</label>{' '}
          <select
            id="audit-entity-type"
            value={entityType}
            onChange={(event) => setEntityType(event.target.value)}
          >
            <option value="">{texts.auditLogFilterAll}</option>
            {entityTypeOptions.map((option) => (
              <option key={option.value} value={option.value}>
                {option.label}
              </option>
            ))}
          </select>
        </p>
        <p>
          <label htmlFor="audit-from">{texts.auditLogFilterFrom}</label>{' '}
          <input id="audit-from" type="date" value={from} onChange={(event) => setFrom(event.target.value)} />
        </p>
        <p>
          <label htmlFor="audit-to">{texts.auditLogFilterTo}</label>{' '}
          <input id="audit-to" type="date" value={to} onChange={(event) => setTo(event.target.value)} />
        </p>
        <p>
          <button type="submit">{texts.auditLogFilterApply}</button>{' '}
          <button type="button" onClick={handleClear}>
            {texts.auditLogFilterClear}
          </button>
        </p>
      </form>

      {error ? (
        <LiveMessage tone="alert" style={{ color: 'var(--ks-color-feedback-error)', fontWeight: 'var(--ks-font-weight-semibold)' }}>
          {error}
        </LiveMessage>
      ) : loading ? (
        <LiveMessage>{texts.loading}</LiveMessage>
      ) : result ? (
        <>
          <p data-testid="audit-page-range">
            {formatPageRange(result.page, result.pageSize, result.items.length, result.totalCount)}
          </p>
          <p>
            <button
              type="button"
              disabled={result.page <= 1}
              onClick={() => goToPage(result.page - 1)}
            >
              {texts.auditLogPreviousPage}
            </button>{' '}
            <button
              type="button"
              disabled={result.page * result.pageSize >= result.totalCount}
              onClick={() => goToPage(result.page + 1)}
            >
              {texts.auditLogNextPage}
            </button>
          </p>

          {result.items.length === 0 ? (
            <LiveMessage>
              {result.totalCount === 0
                ? hasActiveFilters
                  ? texts.auditLogFilteredEmpty
                  : texts.auditLogEmpty
                : texts.auditLogPageEmpty}
            </LiveMessage>
          ) : (
            <div style={{ overflowX: 'auto', maxWidth: '100%' }}>
              <table
                aria-label={texts.auditLogsTitle}
                style={{ borderCollapse: 'collapse', width: '100%', minWidth: '48rem' }}
              >
                <thead>
                  <tr>
                    <th scope="col" style={cellStyle}>
                      {texts.auditLogColumnTime}
                    </th>
                    <th scope="col" style={cellStyle}>
                      {texts.auditLogColumnActor}
                    </th>
                    <th scope="col" style={cellStyle}>
                      {texts.auditLogColumnAction}
                    </th>
                    <th scope="col" style={cellStyle}>
                      {texts.auditLogColumnEntityType}
                    </th>
                    <th scope="col" style={cellStyle}>
                      {texts.auditLogColumnEntityId}
                    </th>
                  </tr>
                </thead>
                <tbody>
                  {result.items.map((item) => (
                    <tr key={item.id}>
                      <td style={cellStyle}>{formatIstanbulDateTime(item.occurredAtUtc)}</td>
                      <td style={cellStyle}>
                        {item.actorDisplayName && item.actorUsername
                          ? `${item.actorDisplayName} (${item.actorUsername})`
                          : item.actorUserId}
                      </td>
                      <td style={cellStyle}>
                        {item.actionLabel} ({item.action})
                      </td>
                      <td style={cellStyle}>{item.entityTypeLabel}</td>
                      <td style={cellStyle}>{item.entityId}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          )}
        </>
      ) : null}
    </main>
  );
}
