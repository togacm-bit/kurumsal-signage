import { HubConnectionBuilder, HubConnectionState, LogLevel } from '@microsoft/signalr';
import type { SignageScreenAlert } from './client';

export interface SignageAlertConnectionHandlers {
  onAlertChanged: (alert: SignageScreenAlert | null) => void;
  /** Sunucu ekran verisinin değiştiğini bildirdiğinde çağrılır (spec 0019); olay yük taşımaz. */
  onScreenChanged?: () => void;
  onReconnected?: () => void;
}

export interface SignageAlertConnection {
  start(): Promise<void>;
  stop(): Promise<void>;
}

/**
 * `/hubs/signage` SignalR bağlantısı (spec 0007 R-3). Sunucu `AlertChanged` olayıyla aktif
 * uyarıyı veya kaldırıldıysa null yayınlar. Bağlantı kurulamazsa ekran 60 sn poll yedeğiyle
 * çalışmaya devam eder; yeniden bağlanınca `onReconnected` ile veri resync edilir.
 */
export function createSignageAlertConnection(
  handlers: SignageAlertConnectionHandlers
): SignageAlertConnection {
  const connection = new HubConnectionBuilder()
    .withUrl('/hubs/signage')
    .withAutomaticReconnect()
    .configureLogging(LogLevel.Warning)
    .build();

  connection.on('AlertChanged', (alert: SignageScreenAlert | null) => {
    handlers.onAlertChanged(alert ?? null);
  });
  connection.on('ScreenChanged', () => {
    handlers.onScreenChanged?.();
  });
  connection.onreconnected(() => {
    handlers.onReconnected?.();
  });

  return {
    async start() {
      try {
        await connection.start();
      } catch {
        // Hub'a ulaşılamıyorsa ekran mevcut 60 sn polling ile çalışmaya devam eder.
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
