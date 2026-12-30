'use strict';

// Tarayıcı smoke adımının tarayıcısız yargı kuralları (spec 0037 R-3..R-6).
// Girdiler smoke.js'in tarayıcıdan topladığı gözlemlerdir; burada yalnız saf
// değerlendirme yapılır, böylece kurallar smoke.test.js'te tarayıcısız kanıtlanır.
const TOLERANCE_PX = 1;

function describeStep(step) {
  switch (step.type) {
    case 'fill':
      return `doldur "${step.label}"`;
    case 'check':
      return `seç "${step.label}"`;
    case 'click':
      return `tıkla "${step.text}"`;
    case 'expectText':
      return `görünür metin "${step.text}"`;
    case 'expectAbsent':
      return `metin yok "${step.text}"`;
    default:
      return `bilinmeyen adım (${String(step.type)})`;
  }
}

function describeMarker(marker) {
  if (marker.text !== undefined) {
    return `metin "${marker.text}"`;
  }
  return `seçici "${marker.selector}"`;
}

function evaluateOverflow(metrics, label = '') {
  const prefix = label ? `${label}: ` : '';
  if (
    !metrics ||
    typeof metrics.iw !== 'number' ||
    typeof metrics.sw !== 'number' ||
    Number.isNaN(metrics.iw) ||
    Number.isNaN(metrics.sw)
  ) {
    return [`${prefix}taşma ölçümü alınamadı`];
  }
  const failures = [];
  if (metrics.sw > metrics.iw + TOLERANCE_PX) {
    failures.push(`${prefix}yatay taşma var (scrollWidth=${metrics.sw}, innerWidth=${metrics.iw})`);
  }
  const offenders = Array.isArray(metrics.offenders) ? metrics.offenders : [];
  if (offenders.length > 0) {
    failures.push(`${prefix}viewport sağ kenarını aşan görünür öğeler: ${offenders.join(', ')}`);
  }
  return failures;
}

function evaluateMarkers(markers, observedMarkers) {
  const failures = [];
  const seen = Array.isArray(observedMarkers) ? observedMarkers : [];
  for (const marker of markers || []) {
    const result = seen.find(
      (entry) =>
        entry &&
        entry.marker &&
        entry.marker.text === marker.text &&
        entry.marker.selector === marker.selector
    );
    if (!result) {
      failures.push(`işaretçi yoklanmadı: ${describeMarker(marker)}`);
    } else if (!result.found) {
      failures.push(`beklenen görünür işaretçi yok: ${describeMarker(marker)}`);
    }
  }
  return failures;
}

function evaluateSteps(run, observedSteps) {
  const failures = [];
  const steps = run.flow.steps || [];
  const seen = Array.isArray(observedSteps) ? observedSteps : [];
  steps.forEach((step, index) => {
    const result = seen[index];
    if (!result) {
      failures.push(`adım çalıştırılmadı: ${describeStep(step)}`);
      return;
    }
    if (!result.ok) {
      const detail = result.detail ? ` (${result.detail})` : '';
      failures.push(`adım başarısız — ${describeStep(step)}${detail}`);
    }
  });
  return failures;
}

function evaluateReadOnly(run, observedControls) {
  if (run.flow.interactive) {
    return [];
  }
  const controls = Array.isArray(observedControls) ? observedControls : [];
  if (controls.length > 0) {
    return [`salt-okunur ekranda etkileşim denetimi var: ${controls.join(', ')}`];
  }
  return [];
}

function evaluateRun(run, observed = {}) {
  const failures = [];

  if (!run || !run.runId || !run.flow || !run.viewport) {
    return { ok: false, failures: ['koşu tanımı eksik'] };
  }

  const overflows = Array.isArray(observed.overflows) ? observed.overflows : [];
  if (overflows.length === 0) {
    failures.push('taşma ölçümü yok (başlangıç ve son durum ölçülmeli)');
  } else {
    for (const entry of overflows) {
      failures.push(...evaluateOverflow(entry.metrics, entry.label || 'durum'));
    }
  }

  failures.push(...evaluateMarkers(run.flow.markers, observed.markers));
  failures.push(...evaluateSteps(run, observed.steps));
  failures.push(...evaluateReadOnly(run, observed.interactiveControls));

  return {
    ok: failures.length === 0,
    failures: failures.map((failure) => `${run.runId}: ${failure}`)
  };
}

module.exports = {
  TOLERANCE_PX,
  describeStep,
  describeMarker,
  evaluateOverflow,
  evaluateMarkers,
  evaluateSteps,
  evaluateReadOnly,
  evaluateRun
};
