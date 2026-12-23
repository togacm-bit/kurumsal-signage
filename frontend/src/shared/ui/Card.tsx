import type { ReactNode } from 'react';

interface CardProps {
  title?: string;
  className?: string;
  children: ReactNode;
}

export function Card({ title, className, children }: CardProps) {
  const classes = ['ks-card', className].filter(Boolean).join(' ');
  return (
    <section className={classes}>
      {title && <h2 className="ks-card__title">{title}</h2>}
      <div className="ks-card__body">{children}</div>
    </section>
  );
}
