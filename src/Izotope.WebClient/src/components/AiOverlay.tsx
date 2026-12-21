import { useEffect, useRef, useState } from 'react';
import { api } from '../api/endpoints';
import type { AiProgram, AiStatus, AiStep, OwnedObject } from '../api/types';
import { useAppStore } from '../store';
import { formatDuration } from '../realtime/bigint';
import { entityIconUrl } from '../api/icons';
import { GlyphTag } from './GlyphTag';

const MAX_STEPS = 20;

function emptyProgram(): AiProgram {
  return { name: 'Миссия', repeat: false, steps: [] };
}

function renderStepSummary(step: AiStep) {
  if (step.type === 'fly_to') {
    return <>fly_to {step.glyph ? <GlyphTag glyph={step.glyph} /> : '—'}</>;
  }
  if (step.type === 'mine') return `mine ${step.property || '—'}`;
  if (step.type === 'wait') return `wait ${step.hours ?? 0} ч`;
  return step.type;
}

export function AiOverlay({ embedded = false }: { embedded?: boolean }) {
  const objects = useAppStore((s) => s.objects);
  const selectedEntityId = useAppStore((s) => s.selectedEntityId);
  const refreshObjects = useAppStore((s) => s.refreshObjects);
  const setOverlay = useAppStore((s) => s.setOverlay);
  const liveLines = useAppStore((s) => s.liveLines);
  const highlightGlyph = useAppStore((s) => s.highlightGlyph);
  const radar = useAppStore((s) => s.radar);
  const saveAiProgram = useAppStore((s) => s.saveAiProgram);
  const aiControl = useAppStore((s) => s.aiControl);
  const aiDelete = useAppStore((s) => s.aiDelete);

  const aiObjects = objects.filter((item) => item.hasAi);
  const [entityId, setEntityId] = useState<string>(() => {
    const selected = objects.find((item) => item.id === selectedEntityId && item.hasAi);
    return selected?.id ?? aiObjects[0]?.id ?? '';
  });
  const [status, setStatus] = useState<AiStatus | null>(null);
  const [program, setProgram] = useState<AiProgram>(emptyProgram());
  const [enabled, setEnabled] = useState(true);
  const [busy, setBusy] = useState(false);
  const [dragIndex, setDragIndex] = useState<number | null>(null);
  const [dragOver, setDragOver] = useState<number | null>(null);
  const [waitAnchor, setWaitAnchor] = useState(0);
  const [now, setNow] = useState(Date.now());
  const loadedEntityRef = useRef<string>('');

  useEffect(() => {
    void refreshObjects();
  }, [refreshObjects]);

  useEffect(() => {
    if (entityId && aiObjects.some((item) => item.id === entityId)) return;
    const next = aiObjects.find((item) => item.id === selectedEntityId)?.id ?? aiObjects[0]?.id ?? '';
    setEntityId(next);
  }, [objects, selectedEntityId, entityId, aiObjects]);

  useEffect(() => {
    if (!entityId) {
      setStatus(null);
      loadedEntityRef.current = '';
      return;
    }
    let cancelled = false;
    const load = async () => {
      try {
        const result = await api.aiStatus(entityId);
        if (cancelled) return;
        setStatus(result);
        if (loadedEntityRef.current !== entityId) {
          loadedEntityRef.current = entityId;
          setProgram(result.program ?? emptyProgram());
          setEnabled(result.enabled || result.program == null);
        }
      } catch {
        if (!cancelled) setStatus(null);
      }
    };
    void load();
    const timer = setInterval(() => void load(), 3000);
    return () => { cancelled = true; clearInterval(timer); };
  }, [entityId]);

  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 1000);
    return () => clearInterval(timer);
  }, []);

  useEffect(() => {
    setWaitAnchor(Date.now());
  }, [status?.message, status?.stepIndex, status?.status]);

  const currentWaitSeconds = (() => {
    if (!status?.message) return null;
    const match = /Ожидание:\s*(\d+)\s*ч/.exec(status.message);
    if (!match) return null;
    const hours = Number(match[1]);
    const elapsed = Math.max(0, Math.floor((now - waitAnchor) / 1000));
    return Math.max(0, hours * 3600 - elapsed);
  })();

  const radarGlyph = highlightGlyph
    || radar?.observer.targetGlyph
    || radar?.observer.currentGlyph
    || '';

  const updateStep = (index: number, patch: Partial<AiStep>) => {
    setProgram((prev) => ({
      ...prev,
      steps: prev.steps.map((step, i) => (i === index ? { ...step, ...patch } : step)),
    }));
  };

  const addStep = (type: AiStep['type']) => {
    if (program.steps.length >= MAX_STEPS) return;
    const step: AiStep = type === 'fly_to'
      ? { type, glyph: radarGlyph }
      : type === 'mine'
        ? { type, property: status?.automatableProperties[0]?.reader ?? 'mining.t1' }
        : { type, hours: 24 };
    setProgram((prev) => ({ ...prev, steps: [...prev.steps, step] }));
  };

  const removeStep = (index: number) => {
    setProgram((prev) => ({ ...prev, steps: prev.steps.filter((_, i) => i !== index) }));
  };

  const moveStep = (from: number, to: number) => {
    if (from === to || to < 0 || to >= program.steps.length) return;
    setProgram((prev) => {
      const next = [...prev.steps];
      const [item] = next.splice(from, 1);
      next.splice(to, 0, item);
      return { ...prev, steps: next };
    });
  };

  const loadStatus = async () => {
    if (!entityId) return;
    try {
      const result = await api.aiStatus(entityId);
      setStatus(result);
      if (loadedEntityRef.current !== entityId) {
        loadedEntityRef.current = entityId;
        setProgram(result.program ?? emptyProgram());
        setEnabled(result.enabled || result.program == null);
      }
    } catch {
      setStatus(null);
    }
  };

  const save = async () => {
    if (!entityId) return;
    const normalized: AiProgram = {
      name: program.name.trim(),
      repeat: program.repeat,
      steps: program.steps.map((step) => {
        if (step.type === 'fly_to') return { type: 'fly_to', glyph: (step.glyph ?? '').trim() };
        if (step.type === 'mine') return { type: 'mine', property: (step.property ?? '').trim() };
        return { type: 'wait', hours: Number(step.hours ?? 1) };
      }),
    };
    setBusy(true);
    const ok = await saveAiProgram(entityId, normalized, enabled);
    setBusy(false);
    if (ok) {
      loadedEntityRef.current = '';
      await loadStatus();
    }
  };

  const control = async (action: 'pause' | 'resume' | 'restart') => {
    if (!entityId) return;
    setBusy(true);
    const ok = await aiControl(entityId, action);
    setBusy(false);
    if (ok) await loadStatus();
  };

  const clearProgram = async () => {
    if (!entityId) return;
    setBusy(true);
    const ok = await aiDelete(entityId);
    setBusy(false);
    if (ok) {
      setProgram(emptyProgram());
      setStatus(null);
      loadedEntityRef.current = '';
      await loadStatus();
    }
  };

  const automatable = status?.automatableProperties ?? [];
  const aiJournal = liveLines.filter((line) => line.kind === 'ai' || line.kind.startsWith('ai.')).slice(0, 30);
  const activeIndex = status?.program ? status.stepIndex : -1;
  const validation = (() => {
    if (program.steps.length === 0) return 'Добавьте хотя бы один шаг (1..20).';
    if (program.steps.length > MAX_STEPS) return `Не больше ${MAX_STEPS} шагов.`;
    for (let i = 0; i < program.steps.length; i++) {
      const step = program.steps[i];
      if (step.type === 'fly_to' && !step.glyph?.trim()) return `Шаг ${i + 1}: нужен глиф.`;
      if (step.type === 'mine' && !step.property?.trim()) return `Шаг ${i + 1}: выберите свойство.`;
      if (step.type === 'wait' && (!Number.isFinite(step.hours) || (step.hours ?? 0) < 1 || (step.hours ?? 0) > 720)) {
        return `Шаг ${i + 1}: часы 1..720.`;
      }
    }
    return '';
  })();

  const renderObjectSelect = (items: OwnedObject[]) => (
    <select value={entityId} onChange={(event) => setEntityId(event.target.value)}>
      {items.map((item) => (
        <option key={item.id} value={item.id}>{item.name} · {item.id}</option>
      ))}
    </select>
  );

  return (
    <div className={embedded ? 'ai-module' : 'overlay-shell ai-overlay'}>
      {!embedded && <div className="overlay-head">
        <div>
          <div className="overlay-kicker">АВТОМАТИЗАЦИЯ ПОВЕДЕНИЯ · STATE[&quot;AI&quot;]</div>
          <h2>ИИ-СЕКВЕНСОР</h2>
        </div>
        <div className="ai-object-picker">
          <span className="field-label">ОБЪЕКТ</span>
          {entityId && <img className="inline-icon pixelated" src={entityIconUrl(entityId)} width={24} height={24} alt="" />}
          {aiObjects.length > 0
            ? renderObjectSelect(aiObjects)
            : <span className="hint">Нет объектов с hasAi</span>}
        </div>
        <button className="btn" onClick={() => setOverlay('bridge')}>× НА МОСТИК</button>
      </div>}

      <div className={embedded ? 'ai-module-body' : 'overlay-body ai-body'}>
        {aiObjects.length === 0 && (
          <div className="overlay-placeholder">
            <h3>НЕТ ОБЪЕКТОВ С ИИ</h3>
            <p className="hint">Нужен объект со свойством механики <code>ai</code> (hasAi=true).</p>
            <button className="btn" onClick={() => void refreshObjects()}>ОБНОВИТЬ СПИСОК</button>
          </div>
        )}

        {aiObjects.length > 0 && (
          <>
            <div className="ai-status-strip">
              <span className={`mini-tag ${status?.enabled ? 'sonar' : 'dim'}`}>
                {status?.enabled ? 'ЗАПУЩЕНО' : 'ПАУЗА / ВЫКЛ'}
              </span>
              <span className="ai-status-name">{status?.status ?? '—'}</span>
              <span className="hint">{status?.message || 'нет сообщения'}</span>
              {currentWaitSeconds != null && (
                <span className="mini-tag amber">ОСТАЛОСЬ ОЖИДАНИЯ: {formatDuration(currentWaitSeconds)}</span>
              )}
              <span className="hint">шаг {status ? status.stepIndex + 1 : 0} / {status?.stepsTotal ?? program.steps.length}</span>
              <span className="hint">ход #{status?.lastTickTurn ?? 0}</span>
              <div className="ai-head-actions">
                <button className="btn small" disabled={busy || !status?.program} onClick={() => void control('pause')}>ПАУЗА</button>
                <button className="btn small" disabled={busy || !status?.program} onClick={() => void control('resume')}>ПРОДОЛЖИТЬ</button>
                <button className="btn small" disabled={busy || !status?.program} onClick={() => void control('restart')}>ЗАНОВО</button>
                <button className="btn small" disabled={busy || !status?.program} onClick={() => void clearProgram()}>ОЧИСТИТЬ</button>
              </div>
            </div>

            <div className="ai-grid">
              <div className="workshop-card ai-editor">
                <div className="ai-program-meta">
                  <label className="ai-name-field">
                    <span className="field-label">НАЗВАНИЕ ПРОГРАММЫ</span>
                    <input
                      className="text-input"
                      maxLength={80}
                      value={program.name}
                      onChange={(event) => setProgram((prev) => ({ ...prev, name: event.target.value }))}
                    />
                  </label>
                  <label className="ai-check">
                    <input
                      type="checkbox"
                      checked={program.repeat}
                      onChange={(event) => setProgram((prev) => ({ ...prev, repeat: event.target.checked }))}
                    />
                    <span>ПОВТОРЯТЬ ЦИКЛ</span>
                  </label>
                  <label className="ai-check">
                    <input
                      type="checkbox"
                      checked={enabled}
                      onChange={(event) => setEnabled(event.target.checked)}
                    />
                    <span>ВКЛЮЧЕНА ПОСЛЕ СОХРАНЕНИЯ</span>
                  </label>
                </div>

                <div className="ai-steps-head">
                  <span>ЛЕНТА ШАГОВ · {program.steps.length}/{MAX_STEPS}</span>
                  <span className="hint">Перетащите шаг для изменения порядка</span>
                </div>

                <div className="ai-steps">
                  {program.steps.length === 0 && (
                    <div className="hint">Шагов нет. Добавьте fly_to, mine или wait.</div>
                  )}
                  {program.steps.map((step, index) => {
                    const active = index === activeIndex && Boolean(status?.program);
                    return (
                      <div
                        key={index}
                        className={`ai-step ${active ? 'active' : ''} ${dragOver === index ? 'drag-over' : ''}`}
                        draggable
                        onDragStart={() => setDragIndex(index)}
                        onDragOver={(event) => { event.preventDefault(); setDragOver(index); }}
                        onDragLeave={() => setDragOver((prev) => (prev === index ? null : prev))}
                        onDrop={(event) => {
                          event.preventDefault();
                          if (dragIndex != null) moveStep(dragIndex, index);
                          setDragIndex(null);
                          setDragOver(null);
                        }}
                        onDragEnd={() => { setDragIndex(null); setDragOver(null); }}
                      >
                        <span className="ai-step-grip">⋮⋮</span>
                        <span className={`ai-step-index ${active ? 'active' : ''}`}>{index + 1}</span>
                        <select
                          className="ai-step-type"
                          value={step.type}
                          onChange={(event) => {
                            const type = event.target.value as AiStep['type'];
                            if (type === 'fly_to') updateStep(index, { type, glyph: step.glyph || radarGlyph });
                            else if (type === 'mine') updateStep(index, { type, property: step.property || automatable[0]?.reader || 'mining.t1' });
                            else updateStep(index, { type, hours: step.hours || 24 });
                          }}
                        >
                          <option value="fly_to">fly_to</option>
                          <option value="mine">mine</option>
                          <option value="wait">wait</option>
                        </select>

                        {step.type === 'fly_to' && (
                          <div className="ai-step-fields">
                            <input
                              className="text-input mono small"
                              placeholder="⟨глиф сектора⟩"
                              value={step.glyph ?? ''}
                              onChange={(event) => updateStep(index, { glyph: event.target.value })}
                            />
                            <button
                              className="btn small"
                              title="Подставить глиф с радара / выделения"
                              disabled={!radarGlyph}
                              onClick={() => updateStep(index, { glyph: radarGlyph })}
                            >С РАДАРА</button>
                          </div>
                        )}

                        {step.type === 'mine' && (
                          <div className="ai-step-fields">
                            <select
                              value={step.property ?? ''}
                              onChange={(event) => updateStep(index, { property: event.target.value })}
                            >
                              {automatable.length === 0 && <option value={step.property ?? ''}>{step.property || '— нет automatable —'}</option>}
                              {automatable.map((property) => (
                                <option key={property.id} value={property.reader}>
                                  {property.reader} · {property.title}
                                </option>
                              ))}
                            </select>
                            {automatable.length === 0 && <span className="mini-tag danger">НЕТ ДОСТУПНЫХ СВОЙСТВ</span>}
                          </div>
                        )}

                        {step.type === 'wait' && (
                          <div className="ai-step-fields">
                            <input
                              className="text-input mono small"
                              type="number"
                              min={1}
                              max={720}
                              value={step.hours ?? 24}
                              onChange={(event) => updateStep(index, { hours: Number(event.target.value) })}
                            />
                            <span className="hint">часов (1..720)</span>
                          </div>
                        )}

                        <span className="ai-step-state">
                          {active && <span className="mini-tag amber">АКТИВЕН</span>}
                        </span>
                        <div className="ai-step-actions">
                          <button className="icon-btn" disabled={index === 0} onClick={() => moveStep(index, index - 1)} title="Выше">↑</button>
                          <button className="icon-btn" disabled={index === program.steps.length - 1} onClick={() => moveStep(index, index + 1)} title="Ниже">↓</button>
                          <button className="icon-btn danger" onClick={() => removeStep(index)} title="Удалить">×</button>
                        </div>
                      </div>
                    );
                  })}
                </div>

                <div className="ai-add-row">
                  <button className="btn small" disabled={program.steps.length >= MAX_STEPS} onClick={() => addStep('fly_to')}>+ FLY_TO</button>
                  <button className="btn small" disabled={program.steps.length >= MAX_STEPS} onClick={() => addStep('mine')}>+ MINE</button>
                  <button className="btn small" disabled={program.steps.length >= MAX_STEPS} onClick={() => addStep('wait')}>+ WAIT</button>
                  <span className="hint">Глиф с радара: {radarGlyph ? <GlyphTag glyph={radarGlyph} /> : '—'}</span>
                </div>

                {validation && <div className="overlay-error">{validation}</div>}
                <button className="btn primary full" disabled={busy || Boolean(validation)} onClick={() => void save()}>
                  {busy ? 'СОХРАНЕНИЕ…' : 'СОХРАНИТЬ ПРОГРАММУ'}
                </button>
                {status?.program && (
                  <div className="hint">
                    Сохранённая программа: {status.program.name || '(без названия)'} ·{' '}
                    {status.program.steps.map((step, index) => (
                      <span key={index}>{index > 0 ? ' → ' : ''}{renderStepSummary(step)}</span>
                    ))}
                  </div>
                )}
              </div>

              <div className="workshop-card ai-journal">
                <div className="workshop-card-head">ЖУРНАЛ ИИ</div>
                {aiJournal.length === 0 && <div className="hint">События ИИ появятся здесь.</div>}
                <div className="ai-journal-list">
                  {aiJournal.map((line) => (
                    <div className="ai-journal-line" key={line.id}>
                      <span className="mono">{line.createdAt ? new Date(line.createdAt).toISOString().slice(11, 19) : '—'}</span>
                      <span>{line.message}</span>
                    </div>
                  ))}
                </div>
                <div className="ai-help">
                  <div className="field-label">ПРАВИЛА</div>
                  <div className="hint">1..20 шагов. <code>fly_to</code> требует свойство speed. <code>mine</code> — только automatable <code>mining.*</code>. <code>wait</code> 1..720 ч. Полный трюм → blocked cargo_full.</div>
                </div>
              </div>
            </div>
          </>
        )}
      </div>
    </div>
  );
}
