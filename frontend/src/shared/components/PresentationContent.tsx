import { useEffect, useRef, useState } from 'react';
import type { SignageContentType } from '../api/client';

/** Sunum içeriğinin gösterim için gereken alanları (signage, eğitmen ve katılımcı ortak). */
export interface PresentationContentItem {
  type: SignageContentType;
  title: string;
  body: string | null;
  url: string | null;
  mediaUrl: string | null;
}

export interface PresentationContentProps {
  content: PresentationContentItem;
  onMediaError?: () => void;
}

/**
 * Signage içerik sunum biçimlerinin ortak bileşeni (spec 0018 R-7). İşaretleme ve stiller
 * signage ekranındaki 0006 biçimleriyle birebir aynıdır. Video oynatılmaya çalışılır;
 * tarayıcı otomatik oynatmayı reddederse oynatıcı kontrolleri görünür kalır (R-7).
 */
export function PresentationContent({ content, onMediaError }: PresentationContentProps) {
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
              onError={() => onMediaError?.()}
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
            onError={() => onMediaError?.()}
            style={{ maxWidth: '100%', maxHeight: '80vh', objectFit: 'contain' }}
          />
          <figcaption style={{ fontSize: '1.5rem', marginTop: '0.75rem' }}>
            {content.title}
          </figcaption>
        </figure>
      );
    case 'Video':
      return <PresentationVideo content={content} onMediaError={onMediaError} />;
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

function PresentationVideo({ content, onMediaError }: PresentationContentProps) {
  const [showControls, setShowControls] = useState(false);
  const videoRef = useRef<HTMLVideoElement | null>(null);

  useEffect(() => {
    setShowControls(false);
    const element = videoRef.current;
    if (!element || typeof element.play !== 'function') {
      return;
    }

    try {
      const attempt = element.play();
      if (attempt && typeof attempt.then === 'function') {
        attempt.then(undefined, () => setShowControls(true));
      }
    } catch {
      // Otomatik oynatma senkron olarak da reddedilebilir; kontroller görünür kalır.
      setShowControls(true);
    }
  }, [content.mediaUrl]);

  return (
    <figure style={{ margin: 0, textAlign: 'center' }}>
      <video
        ref={videoRef}
        src={content.mediaUrl ?? undefined}
        aria-label={content.title}
        muted
        autoPlay
        playsInline
        controls={showControls}
        onError={() => onMediaError?.()}
        style={{ maxWidth: '100%', maxHeight: '80vh' }}
      />
      <figcaption style={{ fontSize: '1.5rem', marginTop: '0.75rem' }}>
        {content.title}
      </figcaption>
    </figure>
  );
}
