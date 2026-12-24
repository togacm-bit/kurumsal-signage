import type { ReactNode } from 'react';

export type StatusBadgeTone = 'active' | 'passive' | 'info' | 'warning' | 'critical';

interface StatusBadgeProps {
  tone: StatusBadgeTone;
  children: ReactNode;
}

export function StatusBadge({ tone, children }: StatusBadgeProps) {
  return (
    <span className="ks-status-badge" data-tone={tone}>
      {children}
    </span>
  );
}
