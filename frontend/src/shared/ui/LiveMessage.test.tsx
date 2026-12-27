import { render, screen } from '@testing-library/react';
import { describe, expect, it } from 'vitest';
import { LiveMessage } from './LiveMessage';

describe('LiveMessage', () => {
  it('persistentRegionsExistEmptyAndKeepNodeIdentity', () => {
    const statusRegion = screen.getByRole('status');
    const alertRegion = screen.getByRole('alert');
    expect(statusRegion).toBeEmptyDOMElement();
    expect(alertRegion).toBeEmptyDOMElement();

    const view = render(<LiveMessage tone="status">Kaydedildi</LiveMessage>);
    expect(screen.getByRole('status')).toBe(statusRegion);
    expect(statusRegion).toHaveTextContent('Kaydedildi');
    expect(alertRegion).toBeEmptyDOMElement();

    view.unmount();
    expect(screen.getByRole('status')).toBe(statusRegion);
    expect(statusRegion).toBeEmptyDOMElement();
    expect(alertRegion).toBeEmptyDOMElement();
  });

  it('combinesActiveMessagesAndClearsOnUnmount', () => {
    const first = render(<LiveMessage tone="status">Birinci mesaj</LiveMessage>);
    const second = render(<LiveMessage tone="status">İkinci mesaj</LiveMessage>);
    const region = screen.getByRole('status');
    expect(region.textContent).toBe('Birinci mesaj İkinci mesaj');

    first.unmount();
    expect(region.textContent).toBe('İkinci mesaj');

    second.unmount();
    expect(region.textContent).toBe('');

    const again = render(<LiveMessage tone="status">İkinci mesaj</LiveMessage>);
    expect(screen.getByRole('status')).toBe(region);
    expect(region.textContent).toBe('İkinci mesaj');

    again.unmount();
    expect(region.textContent).toBe('');
  });

  it('rendersVisibleContentWithoutLiveRole', () => {
    render(
      <LiveMessage
        tone="alert"
        as="div"
        id="visible-error"
        className="ks-visible"
        style={{ color: '#991b1b' }}
      >
        <span>Birinci satır</span> <span>İkinci satır</span>
      </LiveMessage>
    );

    const visible = document.getElementById('visible-error') as HTMLElement;
    expect(visible.tagName).toBe('DIV');
    expect(visible).toHaveClass('ks-visible');
    expect(visible).toHaveStyle({ color: '#991b1b' });
    expect(visible).toHaveTextContent('Birinci satır');
    expect(visible).toHaveTextContent('İkinci satır');
    expect(visible).not.toHaveAttribute('role');
    expect(visible).not.toHaveAttribute('aria-live');

    const alertRegion = screen.getByRole('alert');
    expect(alertRegion).not.toBe(visible);
    expect(alertRegion.textContent).toBe('Birinci satır İkinci satır');
  });

  it('announcesAlertAndStatusSeparately', () => {
    render(
      <>
        <LiveMessage tone="alert">İşlem başarısız</LiveMessage>
        <LiveMessage tone="status">Kaydedildi</LiveMessage>
      </>
    );

    const statusRegion = screen.getByRole('status');
    const alertRegion = screen.getByRole('alert');
    expect(statusRegion).toHaveAttribute('aria-live', 'polite');
    expect(alertRegion).toHaveAttribute('aria-live', 'assertive');
    expect(alertRegion.textContent).toBe('İşlem başarısız');
    expect(statusRegion.textContent).toBe('Kaydedildi');
  });
});
