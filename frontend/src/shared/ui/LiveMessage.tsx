import { createElement, isValidElement, useEffect, useId, type HTMLAttributes, type ReactNode } from 'react';
import { announce, removeAnnouncement, type LiveTone } from './liveAnnouncer';

type LiveMessageTag = 'p' | 'div' | 'span' | 'section';

interface LiveMessageProps extends HTMLAttributes<HTMLElement> {
  tone?: LiveTone;
  as?: LiveMessageTag;
  children?: ReactNode;
}

function flattenText(node: ReactNode): string {
  if (node === null || node === undefined || typeof node === 'boolean') {
    return '';
  }
  if (typeof node === 'string' || typeof node === 'number') {
    return String(node);
  }
  if (Array.isArray(node)) {
    let out = '';
    for (const child of node) {
      const piece = flattenText(child);
      if (!piece) {
        continue;
      }
      if (out && isValidElement(child)) {
        out = `${out.trimEnd()} `;
      }
      out += piece;
    }
    return out;
  }
  if (isValidElement(node)) {
    return flattenText((node.props as { children?: ReactNode }).children);
  }
  return '';
}

export function LiveMessage({ tone = 'status', as: Tag = 'p', children, ...rest }: LiveMessageProps) {
  const id = useId();
  const text = flattenText(children);

  useEffect(() => {
    if (!text.trim()) {
      removeAnnouncement(id);
      return;
    }

    announce(id, tone, text);
    return () => removeAnnouncement(id);
  }, [id, tone, text]);

  return createElement(Tag, rest, children);
}
