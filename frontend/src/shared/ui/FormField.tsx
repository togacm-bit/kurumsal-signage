interface FormFieldProps {
  id: string;
  label: string;
  value: string;
  onChange: (value: string) => void;
  type?: string;
  name?: string;
  autoComplete?: string;
  required?: boolean;
  minLength?: number;
  min?: number;
  max?: number;
  placeholder?: string;
  disabled?: boolean;
  rows?: number;
  error?: string | null;
  hint?: string;
  multiline?: boolean;
}

export function FormField({
  id,
  label,
  value,
  onChange,
  type = 'text',
  name,
  autoComplete,
  required,
  minLength,
  min,
  max,
  placeholder,
  disabled,
  rows,
  error,
  hint,
  multiline
}: FormFieldProps) {
  const hintId = hint ? `${id}-hint` : undefined;
  const errorId = error ? `${id}-error` : undefined;
  const describedBy = errorId ?? hintId;

  return (
    <div className="ks-field">
      <label className="ks-field__label" htmlFor={id}>
        {label}
      </label>
      {multiline ? (
        <textarea
          id={id}
          name={name}
          className="ks-field__control"
          value={value}
          onChange={(event) => onChange(event.target.value)}
          required={required}
          disabled={disabled}
          placeholder={placeholder}
          rows={rows}
          aria-invalid={error ? true : undefined}
          aria-describedby={describedBy}
        />
      ) : (
        <input
          id={id}
          name={name}
          className="ks-field__control"
          type={type}
          autoComplete={autoComplete}
          value={value}
          onChange={(event) => onChange(event.target.value)}
          required={required}
          minLength={minLength}
          min={min}
          max={max}
          placeholder={placeholder}
          disabled={disabled}
          aria-invalid={error ? true : undefined}
          aria-describedby={describedBy}
        />
      )}
      {hint && (
        <p id={hintId} className="ks-field__hint">
          {hint}
        </p>
      )}
      {error && (
        <p id={errorId} role="alert" className="ks-field__error">
          {error}
        </p>
      )}
    </div>
  );
}
