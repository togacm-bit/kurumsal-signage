import type { ReactNode } from 'react';
import { LiveMessage } from './LiveMessage';

export type NoticeVariant = 'error' | 'success' | 'warning' | 'info';

interface NoticeProps {
  variant?: NoticeVariant;
  className?: string;
  children: ReactNode;
}

export function Notice({ variant = 'info', className, children }: NoticeProps) {
  const classes = ['ks-notice', `ks-notice--${variant}`, className].filter(Boolean).join(' ');
  return (
    <LiveMessage tone={variant === 'error' ? 'alert' : 'status'} className={classes}>
      {children}
    </LiveMessage>
  );
}
