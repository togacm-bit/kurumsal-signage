import { useEffect, useRef, useState, type CSSProperties } from 'react';
import { createSignageAlertConnection } from '../../shared/api/alertHub';
import {
  fetchSignageScreen,
  type SignageAlertLevel,
  type SignageBroadcast,
  type SignageBroadcastQuestion,
  type SignageBroadcastTraining,
  type SignageScreenAlert,
  type SignageScreenContent,
  type SignageScreenState
} from '../../shared/api/client';
import { createQuizLiveConnection } from '../../shared/api/quizLiveHub';
import { createTrainingConnection } from '../../shared/api/trainingHub';
import { texts } from '../../shared/texts';
import { formatIstanbulDateTime, optionLetter } from './signageBroadcastFormat';
import { WeatherWidget } from './WeatherWidget';

/** Dakikalık ekran yenileme (plan 0003 R-1): yeni takvim gününde sayaç kendiliğinden güncellenir. */
const SCREEN_REFRESH_INTERVAL_MS = 60_000;
const CLOCK_TICK_MS = 1_000;

// Etiketler generic (<p>) öğede aria-label ile verilemez (aria-prohibited-attr); görsel olarak
// gizli metin olarak eklenir (spec 0014 fix-1, L-1).
const srOnlyStyle: CSSProperties = {
  position: 'absolute',
  width: 1,
  height: 1,
  margin: -1,
  padding: 0,
  overflow: 'hidden',
  clip: 'rect(0 0 0 0)',
  clipPath: 'inset(50%)',
  whiteSpace: 'nowrap',
  border: 0
};

const alertLevelLabels: Record<SignageAlertLevel, string> = {
  Info: texts.alertLevelInfo,
  Warning: texts.alertLevelWarning,
  Critical: texts.alertLevelCritical
};

const alertStyles: Record<SignageAlertLevel, { backgroundColor: string; color: string; border: string }> = {
  Info: { backgroundColor: '#dbeafe', color: '#1e3a8a', border: '#1d4ed8' },
  Warning: { backgroundColor: '#fef3c7', color: '#78350f', border: '#b45309' },
  Critical: { backgroundColor: '#fee2e2', color: '#7f1d1d', border: '#b91c1c' }
};

function useOrientation(): 'landscape' | 'portrait' {
  const query = '(orientation: portrait)';
  const [orientation, setOrientation] = useState<'landscape' | 'portrait'>(() =>
    typeof window.matchMedia === 'function' && window.matchMedia(query).matches
      ? 'portrait'
      : 'landscape'
  );

  useEffect(() => {
    if (typeof window.matchMedia !== 'function') {
      return;
    }

    const media = window.matchMedia(query);
    const listener = (event: MediaQueryListEvent) =>
      setOrientation(event.matches ? 'portrait' : 'landscape');
    media.addEventListener('change', listener);
    return () => media.removeEventListener('change', listener);
  }, []);

  return orientation;
}

function useIstanbulClock(): string {
  const [now, setNow] = useState(() => Date.now());

  useEffect(() => {
    const timer = window.setInterval(() => setNow(Date.now()), CLOCK_TICK_MS);
    return () => window.clearInterval(timer);
  }, []);

  return new Intl.DateTimeFormat('tr-TR', {
    timeZone: 'Europe/Istanbul',
    hour: '2-digit',
    minute: '2-digit'
  }).format(now);
}

interface PausedContent {
  contentId: string;
  remainingMs: number;
}

/**
 * Açık canlı sınav sorusu için yerel saniyelik geri sayım (spec 0014 R-2, R-4). Sunucu
 * `remainingSeconds` değerini tazeler; sıfırda ekran durumu yeniden yükleyerek kapalı soru /
 * doğru cevap görünümüne geçer (0011 istemci deseni).
 */
function useQuestionCountdown(question: SignageBroadcastQuestion | null): number {
  const key = question ? `${question.id}:${question.isOpen}:${question.remainingSeconds}` : '';
  const [tick, setTick] = useState<{ key: string; remaining: number } | null>(null);

  useEffect(() => {
    if (!question || !question.isOpen) {
      return;
    }

    let current = Math.max(0, question.remainingSeconds);
    setTick({ key, remaining: current });
    if (current === 0) {
      return;
    }

    const interval = window.setInterval(() => {
      current = Math.max(0, current - 1);
      setTick({ key, remaining: current });
      if (current === 0) {
        window.clearInterval(interval);
      }
    }, 1_000);
    return () => window.clearInterval(interval);
    // eslint-disable-next-line react-hooks/exhaustive-deps -- key sunucu değerleriyle birlikte soruyu temsil eder
  }, [key]);

  if (!question || !question.isOpen) {
    return 0;
  }

  return tick && tick.key === key ? tick.remaining : Math.max(0, question.remainingSeconds);
}

export function SignageScreenPage() {
  const [screen, setScreen] = useState<SignageScreenState | null>(null);
  const [failed, setFailed] = useState(false);
  const [failedContentIds, setFailedContentIds] = useState<ReadonlySet<string>>(() => new Set());
  const [currentContentId, setCurrentContentId] = useState<string | null>(null);
  const [alert, setAlert] = useState<SignageScreenAlert | null>(null);
  const [broadcast, setBroadcast] = useState<SignageBroadcast | null>(null);
  const orientation = useOrientation();
  const clock = useIstanbulClock();

  const liveQuizQuestion = broadcast?.quiz?.currentQuestion ?? null;
  const liveTraining = broadcast?.training ?? null;
  const remainingSeconds = useQuestionCountdown(liveQuizQuestion);

  const alertRef = useRef<SignageScreenAlert | null>(null);
  const lastClearedSentAtUtcRef = useRef<string | null>(null);
  const alertEventVersionRef = useRef(0);
  const broadcastEventVersionRef = useRef(0);
  const loadRef = useRef<() => Promise<void>>(async () => {});
  const pausedContentRef = useRef<PausedContent | null>(null);
  const contentEndsAtRef = useRef<number | null>(null);

  function setCurrentAlert(next: SignageScreenAlert | null) {
    alertRef.current = next;
    setAlert(next);
  }

  // Ekran verisi: ilk yükleme + 60 sn poll. Uyarı durumu, fetch sırasında gelen hub olayından
  // eskiyse (in-flight guard) veya kimliği son gizlenen uyarıyla aynıysa yok sayılır (plan 0007 R-3).
  useEffect(() => {
    let cancelled = false;

    async function load() {
      const versionAtStart = alertEventVersionRef.current;
      const broadcastVersionAtStart = broadcastEventVersionRef.current;
      try {
        const state = await fetchSignageScreen();
        if (cancelled) {
          return;
        }

        setScreen(state);
        setFailed(false);
        // Her başarılı poll yeniden denemeye izin verir (plan 0006 A-6).
        setFailedContentIds(new Set());

        if (broadcastVersionAtStart === broadcastEventVersionRef.current) {
          setBroadcast(state.broadcast ?? null);
        }

        if (versionAtStart === alertEventVersionRef.current) {
          const payloadAlert = state.alert ?? null;
          if (payloadAlert === null) {
            setCurrentAlert(null);
          } else if (lastClearedSentAtUtcRef.current !== payloadAlert.sentAtUtc) {
            lastClearedSentAtUtcRef.current = null;
            setCurrentAlert(payloadAlert);
          }
        }
      } catch {
        if (!cancelled) {
          setFailed(true);
        }
      }
    }

    loadRef.current = load;
    void load();
    // Zamanlayıcı unmount'ta temizlenir — 7/24 açık ekranlarda bellek şişmesin
    // (docs/conventions.md, Known traps; plan 0003 I-6).
    const timer = window.setInterval(load, SCREEN_REFRESH_INTERVAL_MS);
    return () => {
      cancelled = true;
      window.clearInterval(timer);
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps -- yükleme yardımcıları ref tabanlıdır
  }, []);

  // Anlık uyarı kanalı: ilk bağlantı ve her yeniden bağlanmada ekran verisi resync edilir.
  useEffect(() => {
    const connection = createSignageAlertConnection({
      onAlertChanged: (payload) => {
        alertEventVersionRef.current += 1;
        if (payload === null) {
          if (alertRef.current) {
            lastClearedSentAtUtcRef.current = alertRef.current.sentAtUtc;
          }

          setCurrentAlert(null);
          return;
        }

        if (lastClearedSentAtUtcRef.current === payload.sentAtUtc) {
          return;
        }

        lastClearedSentAtUtcRef.current = null;
        setCurrentAlert(payload);
      },
      onReconnected: () => {
        void loadRef.current();
      }
    });
    void connection.start();
    return () => {
      void connection.stop();
    };
    // eslint-disable-next-line react-hooks/exhaustive-deps -- yardımcılar ref tabanlıdır
  }, []);

  // Yerel geri sayım: sunucu saatine güvenilmez; remainingSeconds kadar sonra uyarı gizlenir.
  useEffect(() => {
    if (!alert) {
      return;
    }

    const expires = alert;
    const timer = window.setTimeout(() => {
      lastClearedSentAtUtcRef.current = expires.sentAtUtc;
      setCurrentAlert(null);
    }, Math.max(0, expires.remainingSeconds) * 1000);
    return () => window.clearTimeout(timer);
    // eslint-disable-next-line react-hooks/exhaustive-deps -- yalnız yeni uyarı nesnesi timer'ı sıfırlar
  }, [alert]);

  // Canlı yayın kanalları (spec 0014 R-4): quiz genel durumu ve eğitim oturumu olayları tüm
  // kimlikli bağlantılara gider. Olayda ekran durumu sunucudan tazelenir; bağlantı kurulamazsa
  // ekran 60 sn poll yedeğiyle çalışmaya devam eder.
  useEffect(() => {
    const resync = () => {
      broadcastEventVersionRef.current += 1;
      void loadRef.current();
    };

    const quizConnection = createQuizLiveConnection({
      onPublicStateChanged: resync,
      onReconnected: resync
    });
    void quizConnection.start();

    const trainingConnection = createTrainingConnection({
      onSessionChanged: resync,
      onParticipantsChanged: () => {},
      onReconnected: resync
    });
    void trainingConnection.start();

    return () => {
      void quizConnection.stop();
      void trainingConnection.stop();
    };
  }, []);

  // Açık sorunun süresi ekranda 0'a ulaşınca sunucudan kapalı/doğru cevaplı durumu tazele.
  useEffect(() => {
    if (liveQuizQuestion?.isOpen && remainingSeconds === 0) {
      void loadRef.current();
    }
    // eslint-disable-next-line react-hooks/exhaustive-deps -- yalnız aynı sorunun sıfıra inişi tetikler
  }, [liveQuizQuestion?.id, liveQuizQuestion?.isOpen, remainingSeconds]);

  const contents = screen?.contents ?? [];
  const playable = contents.filter((content) => !failedContentIds.has(content.id));
  const playableSignature = playable.map((content) => content.id).join(',');
  const current =
    playable.find((content) => content.id === currentContentId) ?? playable[0] ?? null;
  const currentId = current?.id ?? null;
  const currentDuration = current?.durationSeconds ?? 0;
  const alertActive = alert !== null;
  const liveBroadcastActive = liveQuizQuestion !== null || liveTraining !== null;
  // Orta alanı kaplayan her katman (uyarı veya canlı yayın) içerik döngüsünü duraklatır.
  const overlayActive = alertActive || liveBroadcastActive;

  // Rotasyon yalnız oynatılabilir liste değiştiğinde ilerler; aynı imzayla gelen 60 sn poll
  // timer'ı başa almaz (plan 0006 R-4). Uyarı görünürken duraklar; kalkınca kalan süreyle devam eder.
  useEffect(() => {
    if (currentId === null || playable.length <= 1) {
      return;
    }

    if (overlayActive) {
      if (contentEndsAtRef.current !== null) {
        pausedContentRef.current = {
          contentId: currentId,
          remainingMs: Math.max(0, contentEndsAtRef.current - Date.now())
        };
        contentEndsAtRef.current = null;
      }

      return;
    }

    const paused = pausedContentRef.current;
    const delayMs =
      paused && paused.contentId === currentId ? paused.remainingMs : currentDuration * 1000;
    pausedContentRef.current = null;
    contentEndsAtRef.current = Date.now() + delayMs;

    const ids = playableSignature.split(',');
    const timer = window.setTimeout(() => {
      contentEndsAtRef.current = null;
      setCurrentContentId((previous) => {
        const position = ids.indexOf(previous ?? currentId);
        return ids[(position + 1) % ids.length];
      });
    }, delayMs);

    return () => window.clearTimeout(timer);
    // eslint-disable-next-line react-hooks/exhaustive-deps -- yalnız içerik/süre/örtü değişimi timer'ı sıfırlar
  }, [currentId, currentDuration, playableSignature, overlayActive]);

  function handleMediaError(contentId: string) {
    if (failedContentIds.has(contentId)) {
      return;
    }

    const nextFailed = new Set(failedContentIds);
    nextFailed.add(contentId);
    setFailedContentIds(nextFailed);

    const failedPosition = contents.findIndex((content) => content.id === contentId);
    for (let step = 1; step <= contents.length; step += 1) {
      const candidate = contents[(failedPosition + step) % contents.length];
      if (!nextFailed.has(candidate.id)) {
        setCurrentContentId(candidate.id);
        return;
      }
    }
    // Oynatılabilir içerik kalmadı: fallback bilgi metni gösterilir.
  }

  function renderAlert(activeAlert: SignageScreenAlert) {
    const style = alertStyles[activeAlert.level];
    return (
      <div
        role="alert"
        data-testid="screen-alert"
        data-level={activeAlert.level}
        style={{
          border: `4px solid ${style.border}`,
          backgroundColor: style.backgroundColor,
          color: style.color,
          padding: '2rem',
          borderRadius: '1rem',
          maxWidth: '90%',
          textAlign: 'center'
        }}
      >
        <p style={{ fontSize: '1.25rem', fontWeight: 700, margin: 0 }}>
          {alertLevelLabels[activeAlert.level]}
        </p>
        <h2
          style={{
            fontSize: '2.5rem',
            margin: '0.5rem 0',
            whiteSpace: 'pre-wrap',
            overflowWrap: 'anywhere'
          }}
        >
          {activeAlert.title}
        </h2>
        <p
          style={{
            fontSize: '1.75rem',
            whiteSpace: 'pre-wrap',
            overflowWrap: 'anywhere',
            margin: 0
          }}
        >
          {activeAlert.message}
        </p>
      </div>
    );
  }

  function renderContent(content: SignageScreenContent) {
    switch (content.type) {
      case 'Text':
        return (
          <div style={{ textAlign: 'center' }}>
            <h2 style={{ fontSize: '2rem', marginBottom: '1rem' }}>{content.title}</h2>
            <p style={{ fontSize: '1.75rem', whiteSpace: 'pre-wrap' }}>{content.body}</p>
          </div>
        );
      case 'Slide':
        return (
          <div style={{ textAlign: 'center' }}>
            <h2 style={{ fontSize: '2rem', marginBottom: '1rem' }}>{content.title}</h2>
            <p style={{ fontSize: '1.5rem', whiteSpace: 'pre-wrap' }}>{content.body}</p>
            {content.mediaUrl && (
              <img
                src={content.mediaUrl}
                alt={content.title}
                onError={() => handleMediaError(content.id)}
                style={{ maxWidth: '100%', maxHeight: '60vh', objectFit: 'contain' }}
              />
            )}
          </div>
        );
      case 'Image':
        return (
          <figure style={{ margin: 0, textAlign: 'center' }}>
            <img
              src={content.mediaUrl ?? undefined}
              alt={content.title}
              onError={() => handleMediaError(content.id)}
              style={{ maxWidth: '100%', maxHeight: '80vh', objectFit: 'contain' }}
            />
            <figcaption style={{ fontSize: '1.5rem', marginTop: '0.75rem' }}>
              {content.title}
            </figcaption>
          </figure>
        );
      case 'Video':
        return (
          <figure style={{ margin: 0, textAlign: 'center' }}>
            <video
              src={content.mediaUrl ?? undefined}
              aria-label={content.title}
              muted
              autoPlay
              playsInline
              onError={() => handleMediaError(content.id)}
              style={{ maxWidth: '100%', maxHeight: '80vh' }}
            />
            <figcaption style={{ fontSize: '1.5rem', marginTop: '0.75rem' }}>
              {content.title}
            </figcaption>
          </figure>
        );
      case 'Pdf':
        // Aynı origin'den servis edilen doğrulanmış PDF: tarayıcı görüntüleyicisi sandbox'ta
        // çalışmadığı için sandbox'sız same-origin iframe kullanılır (plan 0006 A-7).
        return (
          <div style={{ width: '100%' }}>
            <h2 style={{ fontSize: '2rem', marginBottom: '0.75rem' }}>{content.title}</h2>
            <iframe
              src={content.mediaUrl ?? undefined}
              title={content.title}
              style={{ width: '100%', height: '75vh', border: 0 }}
            />
          </div>
        );
      case 'WebPage':
        return (
          <div style={{ width: '100%' }}>
            <h2 style={{ fontSize: '2rem', marginBottom: '0.75rem' }}>{content.title}</h2>
            <iframe
              src={content.url ?? undefined}
              title={content.title}
              sandbox=""
              referrerPolicy="no-referrer"
              style={{ width: '100%', height: '75vh', border: 0 }}
            />
          </div>
        );
      default:
        return null;
    }
  }

  function renderLiveQuiz(question: SignageBroadcastQuestion) {
    const orderText = texts.signageQuestionOrder
      .replace('{order}', String(question.order))
      .replace('{total}', String(question.totalQuestions));

    return (
      <div
        data-testid="screen-live-quiz"
        style={{ textAlign: 'center', width: '100%', maxWidth: '100%' }}
      >
        <h2 style={{ fontSize: '2rem', margin: '0 0 0.5rem' }}>{texts.signageLiveQuizTitle}</h2>
        <p data-testid="live-quiz-order" style={{ fontSize: '1.5rem', margin: '0 0 0.75rem' }}>
          {orderText}
        </p>
        <p
          data-testid="live-quiz-text"
          style={{
            fontSize: '2rem',
            fontWeight: 700,
            margin: '0 0 1rem',
            whiteSpace: 'pre-wrap',
            overflowWrap: 'anywhere'
          }}
        >
          {question.text}
        </p>
        {question.isOpen && (
          <p
            data-testid="live-quiz-remaining"
            style={{ fontSize: '1.75rem', fontWeight: 700, margin: '0 0 1rem' }}
          >
            <span style={srOnlyStyle}>{texts.signageRemainingLabel}: </span>
            {remainingSeconds} {texts.signageRemainingSecondsSuffix}
          </p>
        )}
        <ul
          style={{
            listStyle: 'none',
            padding: 0,
            margin: '0 auto',
            display: 'flex',
            flexDirection: 'column',
            gap: '0.75rem',
            maxWidth: '48rem'
          }}
        >
          {question.options.map((option, index) => {
            const letter = optionLetter(index);
            const isCorrect = !question.isOpen && question.correctAnswer === letter;
            return (
              <li
                key={letter}
                data-testid={`live-quiz-option-${letter}`}
                data-correct={isCorrect ? 'true' : 'false'}
                style={{
                  textAlign: 'left',
                  fontSize: '1.5rem',
                  padding: '0.75rem 1rem',
                  borderRadius: '0.5rem',
                  border: isCorrect ? '4px solid #15803d' : '2px solid #d1d5db',
                  fontWeight: isCorrect ? 700 : 400,
                  overflowWrap: 'anywhere',
                  whiteSpace: 'pre-wrap'
                }}
              >
                <span>{letter}) </span>
                <span>{option}</span>
                {isCorrect && (
                  <strong data-testid="live-quiz-correct-marker" style={{ marginLeft: '0.75rem' }}>
                    {texts.signageCorrectAnswer}
                  </strong>
                )}
              </li>
            );
          })}
        </ul>
      </div>
    );
  }

  function renderLiveTraining(training: SignageBroadcastTraining) {
    return (
      <div
        data-testid="screen-live-training"
        style={{ textAlign: 'center', width: '100%', maxWidth: '100%' }}
      >
        <h2 style={{ fontSize: '2rem', margin: '0 0 0.75rem' }}>
          {texts.signageLiveTrainingTitle}
        </h2>
        <p
          data-testid="live-training-title"
          style={{
            fontSize: '2.25rem',
            fontWeight: 700,
            margin: '0 0 1rem',
            whiteSpace: 'pre-wrap',
            overflowWrap: 'anywhere'
          }}
        >
          {training.title}
        </p>
        {training.description && (
          <p
            data-testid="live-training-description"
            style={{
              fontSize: '1.5rem',
              margin: '0 0 1rem',
              whiteSpace: 'pre-wrap',
              overflowWrap: 'anywhere'
            }}
          >
            {training.description}
          </p>
        )}
        {training.equipmentNames.length > 0 && (
          <p
            data-testid="live-training-equipment"
            style={{ fontSize: '1.5rem', margin: '0 0 0.75rem', overflowWrap: 'anywhere' }}
          >
            <span style={srOnlyStyle}>{texts.signageEquipmentLabel}: </span>
            {training.equipmentNames.join(', ')}
          </p>
        )}
        <p data-testid="live-training-started-at" style={{ fontSize: '1.5rem', margin: 0 }}>
          <span style={srOnlyStyle}>{texts.signageStartedAtLabel}: </span>
          {formatIstanbulDateTime(training.startedAtUtc)}
        </p>
      </div>
    );
  }

  return (
    <main
      data-orientation={orientation}
      style={{
        display: 'grid',
        gridTemplateColumns: orientation === 'portrait' ? '1fr' : '16rem 1fr',
        gridTemplateRows: orientation === 'portrait' ? 'auto 1fr' : '1fr',
        minHeight: '100vh',
        margin: 0,
        color: '#111827',
        fontFamily: 'system-ui, sans-serif'
      }}
    >
      <aside
        aria-label="Ekran kenar alanı"
        style={{
          display: 'flex',
          flexDirection: 'column',
          gap: '2rem',
          padding: '2rem',
          backgroundColor: '#f3f4f6'
        }}
      >
        <div aria-label="Kazasız gün sayacı">
          {screen === null ? (
            <p role="status">{texts.loading}</p>
          ) : screen.counterConfigured ? (
            <>
              <div style={{ fontSize: '4rem', fontWeight: 700 }} data-testid="days-without-accident">
                {screen.daysWithoutAccident}
              </div>
              <div>{texts.signageDaysWithoutAccident}</div>
            </>
          ) : (
            <p>{texts.signageCounterUnconfigured}</p>
          )}
        </div>
        <div aria-label={texts.signageClockLabel} style={{ fontSize: '2rem' }} data-testid="screen-clock">
          {clock}
        </div>
        <WeatherWidget weather={screen?.weather ?? null} />
      </aside>
      <section
        aria-label="Ekran bilgi metni"
        style={{ display: 'grid', placeItems: 'center', padding: '2rem' }}
      >
        {failed && (
          <p role="alert" style={{ alignSelf: 'start' }}>
            {texts.signageLoadError}
          </p>
        )}
        {alert ? (
          renderAlert(alert)
        ) : liveQuizQuestion ? (
          renderLiveQuiz(liveQuizQuestion)
        ) : liveTraining ? (
          renderLiveTraining(liveTraining)
        ) : current ? (
          renderContent(current)
        ) : (
          <p style={{ fontSize: '1.5rem', whiteSpace: 'pre-wrap' }}>{screen?.infoText ?? ''}</p>
        )}
      </section>
    </main>
  );
}
