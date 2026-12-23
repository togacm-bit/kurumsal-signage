import type { ReactNode } from 'react';

export type NoticeVariant = 'error' | 'success' | 'warning' | 'info';

interface NoticeProps {
  variant?: NoticeVariant;
  className?: string;
  children: ReactNode;
}

export function Notice({ variant = 'info', className, children }: NoticeProps) {
  const classes = ['ks-notice', `ks-notice--${variant}`, className].filter(Boolean).join(' ');
  const role = variant === 'error' ? 'alert' : 'status';
  return (
    <p role={role} className={classes}>
      {children}
    </p>
  );
}
