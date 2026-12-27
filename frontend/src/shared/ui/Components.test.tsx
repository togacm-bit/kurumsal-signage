import { fireEvent, render, screen } from '@testing-library/react';
import { describe, expect, it, vi } from 'vitest';
import { Button } from './Button';
import { Card } from './Card';
import { FormField } from './FormField';
import { Notice } from './Notice';
import { PageHeader } from './PageHeader';
import { StatusBadge } from './StatusBadge';

describe('shared/ui primitives', () => {
  it('Button renders variants, respects disabled and forwards clicks', () => {
    const onClick = vi.fn();
    const view = render(
      <Button variant="danger" onClick={onClick}>
        Sil
      </Button>
    );

    const button = screen.getByRole('button', { name: 'Sil' });
    expect(button).toHaveClass('ks-button', 'ks-button--danger');
    expect(button).toHaveAttribute('type', 'button');
    fireEvent.click(button);
    expect(onClick).toHaveBeenCalledTimes(1);

    view.unmount();
    render(
      <Button variant="secondary" disabled onClick={onClick}>
        Pasif
      </Button>
    );
    const disabled = screen.getByRole('button', { name: 'Pasif' });
    expect(disabled).toBeDisabled();
    expect(disabled).toHaveClass('ks-button--secondary');
    fireEvent.click(disabled);
    expect(onClick).toHaveBeenCalledTimes(1);
  });

  it('FormField associates label, hint and error and reports input changes', () => {
    const onChange = vi.fn();
    const view = render(
      <FormField
        id="title"
        label="Başlık"
        value=""
        onChange={onChange}
        hint="En fazla 120 karakter"
        required
      />
    );

    const input = screen.getByLabelText('Başlık');
    expect(input).toHaveAttribute('id', 'title');
    expect(input).toBeRequired();
    expect(input).toHaveAttribute('aria-describedby', 'title-hint');
    expect(input).not.toHaveAttribute('aria-invalid');
    fireEvent.change(input, { target: { value: 'Yeni' } });
    expect(onChange).toHaveBeenCalledWith('Yeni');

    view.unmount();
    render(
      <FormField
        id="title"
        label="Başlık"
        value=""
        onChange={onChange}
        error="Başlık zorunludur."
        hint="En fazla 120 karakter"
      />
    );

    const invalid = screen.getByLabelText('Başlık');
    expect(invalid).toHaveAttribute('aria-invalid', 'true');
    expect(invalid).toHaveAttribute('aria-describedby', 'title-error');
    expect(screen.getByRole('alert')).toHaveTextContent('Başlık zorunludur.');
  });

  it('FormField supports multiline textareas', () => {
    render(<FormField id="body" label="Gövde" value="metin" onChange={vi.fn()} multiline />);

    const field = screen.getByLabelText('Gövde');
    expect(field.tagName).toBe('TEXTAREA');
    expect(field).toHaveValue('metin');
  });

  it('FormField forwards maxLength, inputMode and keeps the hint id', () => {
    const view = render(
      <FormField
        id="duration"
        label="Süre"
        value=""
        onChange={vi.fn()}
        maxLength={20}
        inputMode="numeric"
        hint="5-120 saniye"
      />
    );

    const input = screen.getByLabelText('Süre');
    expect(input).toHaveAttribute('maxlength', '20');
    expect(input).toHaveAttribute('inputmode', 'numeric');
    expect(input).toHaveAttribute('aria-describedby', 'duration-hint');
    expect(document.getElementById('duration-hint')).toHaveTextContent('5-120 saniye');

    view.unmount();
    render(
      <FormField
        id="question-text"
        label="Soru"
        value=""
        onChange={vi.fn()}
        multiline
        maxLength={500}
      />
    );
    expect(screen.getByLabelText('Soru')).toHaveAttribute('maxlength', '500');
  });

  it('Card renders its title as a heading and its content', () => {
    render(
      <Card title="Signage">
        <p>İçerik</p>
      </Card>
    );

    expect(screen.getByRole('heading', { level: 2, name: 'Signage' })).toBeInTheDocument();
    expect(screen.getByText('İçerik')).toBeInTheDocument();
  });

  it('keeps empty persistent live regions available before messages', () => {
    const statusRegion = screen.getByRole('status');
    const alertRegion = screen.getByRole('alert');
    expect(statusRegion).toBeEmptyDOMElement();
    expect(alertRegion).toBeEmptyDOMElement();
    expect(statusRegion).toHaveAttribute('aria-live', 'polite');
    expect(alertRegion).toHaveAttribute('aria-live', 'assertive');

    const view = render(<Notice variant="success">Kaydedildi</Notice>);
    expect(screen.getByRole('status')).toBe(statusRegion);
    expect(statusRegion).toHaveTextContent('Kaydedildi');
    expect(alertRegion).toBeEmptyDOMElement();

    view.unmount();
    expect(screen.getByRole('status')).toBe(statusRegion);
    expect(statusRegion).toBeEmptyDOMElement();
    expect(screen.getByRole('alert')).toBe(alertRegion);
  });

  it('updates persistent alert region instead of remounting it', () => {
    const view = render(<Notice variant="error">Hata oluştu</Notice>);
    const alertRegion = screen.getByRole('alert');
    const statusRegion = screen.getByRole('status');
    expect(alertRegion).toHaveTextContent('Hata oluştu');

    view.rerender(<Notice variant="success">Kaydedildi</Notice>);
    expect(screen.getByRole('alert')).toBe(alertRegion);
    expect(alertRegion).toBeEmptyDOMElement();
    expect(screen.getByRole('status')).toBe(statusRegion);
    expect(statusRegion).toHaveTextContent('Kaydedildi');
  });

  it('Notice keeps visible variant styling and announces through the persistent live regions', () => {
    const view = render(<Notice variant="error">Hata oluştu</Notice>);
    expect(screen.getByRole('alert')).toHaveTextContent('Hata oluştu');
    const errorNotice = screen.getByText('Hata oluştu', { selector: 'p.ks-notice--error' });
    expect(errorNotice).toHaveClass('ks-notice', 'ks-notice--error');
    expect(errorNotice).not.toHaveAttribute('role');
    expect(errorNotice).not.toHaveAttribute('aria-live');

    view.unmount();
    render(<Notice variant="success">Kaydedildi</Notice>);
    expect(screen.getByRole('status')).toHaveTextContent('Kaydedildi');
    const successNotice = screen.getByText('Kaydedildi', { selector: 'p.ks-notice--success' });
    expect(successNotice).toHaveClass('ks-notice', 'ks-notice--success');
    expect(successNotice).not.toHaveAttribute('role');
  });

  it('PageHeader renders the page title, description and actions', () => {
    render(
      <PageHeader
        title="Signage içerikleri"
        description="Kısa açıklama"
        actions={<button type="button">Yeni içerik</button>}
      />
    );

    expect(screen.getByRole('heading', { level: 1, name: 'Signage içerikleri' })).toBeInTheDocument();
    expect(screen.getByText('Kısa açıklama')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Yeni içerik' })).toBeInTheDocument();
  });

  it('StatusBadge carries meaning through text and tone, not color alone', () => {
    const view = render(<StatusBadge tone="active">Aktif</StatusBadge>);
    const active = screen.getByText('Aktif');
    expect(active).toHaveClass('ks-status-badge');
    expect(active).toHaveAttribute('data-tone', 'active');
    expect(active).not.toHaveAttribute('role');

    view.unmount();
    render(<StatusBadge tone="passive">Pasif</StatusBadge>);
    expect(screen.getByText('Pasif')).toHaveAttribute('data-tone', 'passive');

    for (const [tone, label] of [
      ['info', 'Bilgi'],
      ['warning', 'Öncelikli'],
      ['critical', 'Kritik']
    ] as const) {
      const badgeView = render(<StatusBadge tone={tone}>{label}</StatusBadge>);
      const badge = screen.getByText(label);
      expect(badge).toHaveAttribute('data-tone', tone);
      expect(badge).not.toHaveAttribute('role');
      badgeView.unmount();
    }
  });
});
