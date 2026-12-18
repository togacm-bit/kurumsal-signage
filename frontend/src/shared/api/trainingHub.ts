import { HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr';
import type { TrainingParticipant, TrainingSessionSnapshot } from './client';

export interface TrainingConnectionHandlers {
  onSessionChanged: (session: TrainingSessionSnapshot | null) => void;
  onParticipantsChanged: (participants: TrainingParticipant[]) => void;
  onReconnected?: () => void;
}

export interface TrainingConnection {
  start(): Promise<void>;
  stop(): Promise<void>;
}

/**
 * `/hubs/training` SignalR bağlantısı (spec 0009 R-2, R-4, R-5, R-8). Oturum olayı tüm
 * istemcilere, canlı katılımcı listesi yalnız sunucunun eğitmen grubuna eklediği bağlantılara
 * gelir; yeniden bağlanınca istemci REST üzerinden güncel durumu tazeler.
 */
export function createTrainingConnection(
  handlers: TrainingConnectionHandlers
): TrainingConnection {
  const connection = new HubConnectionBuilder()
    .withUrl('/hubs/training')
    .withAutomaticReconnect()
    .configureLogging(LogLevel.Warning)
    .build();

  connection.on('SessionChanged', (session: TrainingSessionSnapshot | null) => {
    handlers.onSessionChanged(session ?? null);
  });
  connection.on('ParticipantsChanged', (participants: TrainingParticipant[]) => {
    handlers.onParticipantsChanged(participants ?? []);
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
