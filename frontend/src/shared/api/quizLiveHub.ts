import { HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr';
import type {
  QuizLiveParticipantView,
  QuizLivePublicView,
  QuizLiveTrainerView
} from './client';

export interface QuizLiveConnectionHandlers {
  onPublicStateChanged?: (state: QuizLivePublicView | null) => void;
  onTrainerStateChanged?: (state: QuizLiveTrainerView | null) => void;
  onParticipantStateChanged?: (state: QuizLiveParticipantView | null) => void;
  onReconnected?: () => void;
}

export interface QuizLiveConnection {
  start(): Promise<void>;
  stop(): Promise<void>;
}

/**
 * `/hubs/quiz` SignalR bağlantısı (spec 0011 R-2, R-4, R-7). Genel durum tüm kimlikli
 * bağlantılara, eğitmen dağılımı yalnız eğitmen grubuna, katılımcı görünümü yalnız ilgili
 * kullanıcının grubuna gelir; yeniden bağlanınca istemci REST üzerinden güncel durumu tazeler.
 */
export function createQuizLiveConnection(
  handlers: QuizLiveConnectionHandlers
): QuizLiveConnection {
  const connection = new HubConnectionBuilder()
    .withUrl('/hubs/quiz')
    .withAutomaticReconnect()
    .configureLogging(LogLevel.Warning)
    .build();

  connection.on('PublicStateChanged', (state: QuizLivePublicView | null) => {
    handlers.onPublicStateChanged?.(state ?? null);
  });
  connection.on('TrainerStateChanged', (state: QuizLiveTrainerView | null) => {
    handlers.onTrainerStateChanged?.(state ?? null);
  });
  connection.on('ParticipantStateChanged', (state: QuizLiveParticipantView | null) => {
    handlers.onParticipantStateChanged?.(state ?? null);
  });
  connection.onreconnected(() => {
    handlers.onReconnected?.();
  });

  return {
    async start() {
      try {
        await connection.start();
      } catch {
        // Hub'a ulaşılamıyorsa sayfa REST üzerinden çalışmaya devam eder.
      }
    },
    async stop() {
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
