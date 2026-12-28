import { HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr';
import type { TrainingParticipant, TrainingSessionSnapshot } from './client';

const RECONNECT_RETRY_INTERVAL_MS = 30_000;

export interface TrainingConnectionHandlers {
  onSessionChanged: (session: TrainingSessionSnapshot | null) => void;
  onParticipantsChanged: (participants: TrainingParticipant[]) => void;
  /** İçeriksiz medya durum sinyali (spec 0035): kanal/söz/rıza değişiminde REST durumu tazelenir. */
  onMediaChanged?: () => void;
  /** Otomatik reconnect veya manuel retry sonrası bağlantı kurulduğunda REST resync için çağrılır. */
  onReconnected?: () => void;
  /** İlk bağlantı başarısız olduğunda veya bağlantı koptuğunda yedek yenilemeyi başlatmak için çağrılır. */
  onDisconnected?: () => void;
}

export interface TrainingConnection {
  start(): Promise<void>;
  stop(): Promise<void>;
}

/**
 * `/hubs/training` SignalR bağlantısı (spec 0009 R-2, R-4, R-5, R-8, spec 0028). Oturum olayı tüm
 * istemcilere, canlı katılımcı listesi yalnız sunucunun eğitmen grubuna eklediği bağlantılara
 * gelir; yeniden bağlanınca istemci REST üzerinden güncel durumu tazeler. Bağlantı kurulamazsa
 * veya otomatik yeniden bağlanma tükenirse `onDisconnected` bildirilir ve 30 saniyede bir yeniden
 * bağlanma denenir.
 */
export function createTrainingConnection(
  handlers: TrainingConnectionHandlers
): TrainingConnection {
  const connection = new HubConnectionBuilder()
    .withUrl('/hubs/training')
    .withAutomaticReconnect()
    .configureLogging(LogLevel.Warning)
    .build();

  let stopped = false;
  let retryTimer: ReturnType<typeof setTimeout> | null = null;

  const clearRetry = () => {
    if (retryTimer !== null) {
      clearTimeout(retryTimer);
      retryTimer = null;
    }
  };

  const scheduleRetry = () => {
    if (stopped || retryTimer !== null) {
      return;
    }

    retryTimer = setTimeout(() => {
      void retryStart();
    }, RECONNECT_RETRY_INTERVAL_MS);
  };

  const retryStart = async () => {
    if (stopped) {
      return;
    }

    retryTimer = null;
    try {
      await connection.start();
    } catch {
      if (!stopped) {
        scheduleRetry();
      }
      return;
    }

    if (stopped) {
      try {
        await connection.stop();
      } catch {
        // Kapanış hatası temizliği engellemez.
      }
      return;
    }

    handlers.onReconnected?.();
  };

  connection.on('SessionChanged', (session: TrainingSessionSnapshot | null) => {
    handlers.onSessionChanged(session ?? null);
  });
  connection.on('ParticipantsChanged', (participants: TrainingParticipant[]) => {
    handlers.onParticipantsChanged(participants ?? []);
  });
  connection.on('MediaChanged', () => {
    handlers.onMediaChanged?.();
  });
  connection.onreconnected(() => {
    handlers.onReconnected?.();
  });
  connection.onclose(() => {
    if (stopped) {
      return;
    }

    handlers.onDisconnected?.();
    scheduleRetry();
  });

  return {
    async start() {
      stopped = false;
      clearRetry();
      try {
        await connection.start();
      } catch {
        if (stopped) {
          return;
        }

        // Hub'a ulaşılamıyorsa sayfa REST üzerinden çalışmaya devam eder.
        handlers.onDisconnected?.();
        scheduleRetry();
      }
    },
    async stop() {
      stopped = true;
      clearRetry();
      if (connection.state === HubConnectionState.Disconnected) {
        return;
      }

      try {
        await connection.stop();
      } catch {
        // Kapanış hatası temizliği engellemez.
      }
    }
  };
}
