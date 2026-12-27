import { useEffect, useState } from 'react';
import { ApiError, fetchConsentRecords, type ConsentRecordRow } from '../../shared/api/client';
import { texts } from '../../shared/texts';
import { LiveMessage } from '../../shared/ui';
import { formatConsentUser, formatIstanbulDateTime } from './consentFormat';

const cellStyle = {
  textAlign: 'left' as const,
  padding: '0.5rem',
  borderBottom: '1px solid var(--ks-color-border-hairline)',
  verticalAlign: 'top' as const,
  overflowWrap: 'anywhere' as const
};

function messageOf(error: unknown): string {
  return error instanceof ApiError && error.status < 500 && error.title
    ? error.title
    : texts.consentRecordsLoadError;
}

/**
 * Yönetici Rıza Kayıtları ekranı (spec 0017 R-1, R-6): tüm personel kullanıcılarının Ses/Görüntü
 * güncel rıza durumlarını salt-okunur gösterir; filtre, sayfalama ve dışa aktarma yoktur.
 */
export function ConsentRecordsPage() {
  const [loadState, setLoadState] = useState<'loading' | 'ready' | 'error'>('loading');
  const [forbidden, setForbidden] = useState(false);
  const [rows, setRows] = useState<ConsentRecordRow[]>([]);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;
    void (async () => {
      try {
        const response = await fetchConsentRecords();
        if (!cancelled) {
          setRows(response.items);
          setLoadState('ready');
        }
      } catch (caught) {
        if (cancelled) {
          return;
        }

        if (caught instanceof ApiError && caught.status === 403) {
          setForbidden(true);
          setLoadState('ready');
          return;
        }

        setError(messageOf(caught));
        setLoadState('error');
      }
    })();

    return () => {
      cancelled = true;
    };
  }, []);

  if (forbidden) {
    return (
      <main style={{ fontFamily: 'var(--ks-font-family)', maxWidth: '72rem', margin: '3rem auto', padding: '0 1rem' }}>
        <h1>{texts.noPermissionTitle}</h1>
        <p>{texts.noPermissionMessage}</p>
      </main>
    );
  }

  return (
    <main style={{ fontFamily: 'var(--ks-font-family)', maxWidth: '72rem', margin: '3rem auto', padding: '0 1rem' }}>
      <h1>{texts.consentRecordsTitle}</h1>
      <p>{texts.consentRecordsSubtitle}</p>

      {error && loadState === 'error' ? (
        <LiveMessage tone="alert" style={{ color: 'var(--ks-color-feedback-error)', fontWeight: 'var(--ks-font-weight-semibold)' }}>
          {error}
        </LiveMessage>
      ) : loadState === 'loading' ? (
        <LiveMessage>{texts.loading}</LiveMessage>
      ) : rows.length === 0 ? (
        <LiveMessage>{texts.consentRecordsEmpty}</LiveMessage>
      ) : (
        <div style={{ overflowX: 'auto', maxWidth: '100%' }}>
          <table
            aria-label={texts.consentRecordsTitle}
            style={{ borderCollapse: 'collapse', width: '100%', minWidth: '36rem' }}
          >
            <thead>
              <tr>
                <th scope="col" style={cellStyle}>
                  {texts.consentRecordColumnUser}
                </th>
                <th scope="col" style={cellStyle}>
                  {texts.consentRecordColumnType}
                </th>
                <th scope="col" style={cellStyle}>
                  {texts.consentRecordColumnStatus}
                </th>
                <th scope="col" style={cellStyle}>
                  {texts.consentRecordColumnLastEvent}
                </th>
              </tr>
            </thead>
            <tbody>
              {rows.map((row) => (
                <tr key={`${row.userId}-${row.type}`}>
                  <td style={cellStyle}>
                    {formatConsentUser(row.username, row.displayName, row.userId)}
                  </td>
                  <td style={cellStyle}>{row.typeLabel}</td>
                  <td style={cellStyle}>{row.statusLabel}</td>
                  <td style={cellStyle}>
                    {row.lastEventAtUtc
                      ? formatIstanbulDateTime(row.lastEventAtUtc)
                      : texts.consentNoEvent}
                  </td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}
    </main>
  );
}
