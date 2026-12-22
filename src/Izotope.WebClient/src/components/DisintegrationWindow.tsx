import { useEffect, useMemo, useState } from 'react';
import type { OwnedObject } from '../api/types';
import { useAppStore } from '../store';
import { formatExact, formatUInt128, parseBigInt } from '../realtime/bigint';
import { formatCompactDuration } from '../utils/craftTimeMath';
import {
  disintegrationAmounts,
  disintegrationModeLabel,
  disintegrationReasonLabel,
  disintegrationSeconds,
} from '../utils/disintegrationMath';
import { SubstanceName } from './SubstanceName';

interface Props {
  entityId: string;
  objects?: OwnedObject[];
}

/** Окно «Расщепление»: статус устройства, подготовка объёма, расчёт и активный прогресс. */
export function DisintegrationWindow({ entityId, objects }: Props) {
  const status = useAppStore((s) => s.disintegration);
  const storeObjects = useAppStore((s) => s.objects);
  const refresh = useAppStore((s) => s.refreshDisintegration);
  const start = useAppStore((s) => s.startDisintegration);
  const stop = useAppStore((s) => s.stopDisintegration);
  const openModule = useAppStore((s) => s.openModule);
  const mechanicVersion = useAppStore((s) => s.mechanicVersion);
  const pending = useAppStore((s) => s.pending);
  const [amount, setAmount] = useState('');
  const [confirming, setConfirming] = useState(false);
  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState('');
  const [hydratedFor, setHydratedFor] = useState('');

  useEffect(() => {
    let cancelled = false;
    void refresh(entityId);
    const timer = setInterval(() => {
      if (!cancelled) void refresh(entityId);
    }, 3000);
    return () => {
      cancelled = true;
      clearInterval(timer);
    };
  }, [entityId, mechanicVersion, refresh]);

  useEffect(() => {
    setAmount('');
    setConfirming(false);
    setError('');
    setHydratedFor('');
  }, [entityId]);

  const current = status && status.entityId === entityId ? status : null;

  useEffect(() => {
    if (!current || hydratedFor === entityId) return;
    setHydratedFor(entityId);
    if (!current.order) {
      setAmount(current.input.available === '0' ? '' : current.input.available);
    }
  }, [current, entityId, hydratedFor]);

  const order = current?.order ?? null;
  const quantity = parseBigInt(amount || '0');
  const available = parseBigInt(current?.input.available ?? '0');
  const yieldPermille = current?.settings.yieldPermille ?? 800;
  const rate = parseBigInt(current?.ratePerHour ?? '0');
  const calc = disintegrationAmounts(quantity, yieldPermille);
  const calcSeconds = disintegrationSeconds(quantity, rate);
  const amountValid = /^\d+$/.test(amount.trim()) && quantity > 0n && quantity <= available;
  const busy = submitting || pending.some(
    (item) => item.label === 'Запуск расщепления' || item.label === 'Остановка расщепления',
  );
  const orderInitial = parseBigInt(order?.initial ?? '0');
  const orderProcessed = parseBigInt(order?.processed ?? '0');
  const percent = orderInitial > 0n
    ? Number((orderProcessed * 1000n) / orderInitial) / 10
    : 0;

  const allObjects = objects ?? storeObjects;
  const nearbySources = useMemo(
    () => allObjects.filter((item) => item.hasCargo
      && item.templateName !== 'ShipModule'
      && item.id !== entityId
      && item.id !== current?.device?.entityId),
    [allObjects, entityId, current?.device?.entityId],
  );

  const doStart = async () => {
    if (!current || !amountValid || busy) return;
    setSubmitting(true);
    setError('');
    try {
      const ok = await start(entityId, amount.trim(), current.source?.entityId);
      if (ok) {
        setConfirming(false);
      } else {
        setConfirming(false);
        setError('Не удалось запустить расщепление.');
      }
    } finally {
      setSubmitting(false);
    }
  };
  const doStop = async () => {
    if (!current || busy) return;
    setSubmitting(true);
    setError('');
    try {
      const ok = await stop(entityId);
      if (!ok) setError('Не удалось остановить расщепление.');
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="disintegration-window">
      <div className="disintegration-top">
        <div className="disintegration-title">
          <b>РАСЩЕПЛЕНИЕ</b>
          <span className={`mini-tag ${current?.hasDevice ? 'sonar' : 'dim'}`}>
            {disintegrationModeLabel(current?.mode)}
          </span>
        </div>
        <button type="button" className="btn small disintegration-open-cargo" onClick={() => openModule('cargo')}>
          ОТКРЫТЬ ТРЮМ
        </button>
      </div>

      {!current && <div className="hint">Нет данных о расщеплении.</div>}
      {current && (
        <>
          <div className="disintegration-status-line">
            <span>Прибор:</span>
            <b>{current.device ? current.device.name : 'нет свойства/модуля расщепления'}</b>
            {current.device && <span className="mini-tag dim">{current.device.templateName}</span>}
          </div>
          <div className="disintegration-grid">
            <div className="ship-kv">
              <span>Сырьё</span>
              <b>
                <SubstanceName ledgerId={current.input.ledgerId} fallbackName={current.input.name} />
                {' · '}доступно {formatUInt128(available)}
              </b>
            </div>
            <div className="ship-kv">
              <span>Выход</span>
              <b>
                <SubstanceName ledgerId={current.output.ledgerId} fallbackName={current.output.name} />
                {' · '}{current.settings.yieldPermille}‰
              </b>
            </div>
            <div className="ship-kv">
              <span>Скорость</span>
              <b>{formatUInt128(rate)} квант/ч</b>
            </div>
            <div className="ship-kv">
              <span>В трюме</span>
              <b>
                {formatUInt128(parseBigInt(current.output.cargoAvailable))}{' '}
                <SubstanceName ledgerId={current.output.ledgerId} fallbackName={current.output.name} />
              </b>
            </div>
          </div>

          {current.source && (
            <div className="disintegration-source">
              <span>Источник:</span>
              <b>{current.source.name}</b>
              <span className="mono">
                {formatUInt128(parseBigInt(current.source.distance))} / {formatUInt128(parseBigInt(current.source.maxDistance))}
              </span>
              <span className={`mini-tag ${current.source.inRange ? 'sonar' : 'danger'}`}>
                {current.source.inRange ? 'В РАДИУСЕ' : 'ВНЕ РАДИУСА'}
              </span>
            </div>
          )}

          {nearbySources.length > 0 && (
            <div className="disintegration-nearby">
              <span>ИСТОЧНИКИ РЯДОМ:</span>
              {nearbySources.map((item) => (
                <span key={item.id} className="mini-tag dim" title={item.name}>{item.name || item.id}</span>
              ))}
            </div>
          )}

          {!order && (
            <div className="disintegration-prepare">
              <div className="disintegration-prepare-head">ПОДГОТОВКА ОБЪЁМА</div>
              {current.blockedReasons.length > 0 && (
                <div className="reasons disintegration-reasons">
                  {current.blockedReasons.map((reason) => (
                    <div key={reason}>⚠ {disintegrationReasonLabel(reason)}</div>
                  ))}
                </div>
              )}
              <div className="disintegration-amount-row">
                <input
                  className="text-input disintegration-amount"
                  inputMode="numeric"
                  placeholder="количество шлака"
                  value={amount}
                  onChange={(event) => {
                    setAmount(event.target.value.replace(/[^\d]/g, ''));
                    setConfirming(false);
                    setError('');
                  }}
                />
                <button
                  type="button"
                  className="btn small disintegration-fill-all"
                  disabled={busy || available <= 0n}
                  onClick={() => {
                    setAmount(current.input.available);
                    setConfirming(false);
                    setError('');
                  }}
                >Весь шлак</button>
              </div>
              {!amountValid && amount !== '' && (
                <div className="overlay-error">Количество больше доступного сырья или равно нулю.</div>
              )}
              <div className="disintegration-preview">
                <span>ВЫХОД: <b className="mono">{formatUInt128(calc.output)}</b></span>
                <span>ПОТЕРИ: <b className="mono">{formatUInt128(calc.loss)}</b></span>
                <span>ВРЕМЯ: <b className="mono">~{formatCompactDuration(calcSeconds)}</b></span>
              </div>
              {error && <div className="overlay-error">{error}</div>}
              {confirming ? (
                <div className="disintegration-confirm">
                  <div className="confirm-label">
                    Запустить расщепление {formatUInt128(quantity)} {current.input.name || 'сырья'}
                    {' → '}{formatUInt128(calc.output)} {current.output.name || 'выхода'}?
                  </div>
                  <div className="confirm-meta">
                    Потери: {formatUInt128(calc.loss)} · время: ~{formatCompactDuration(calcSeconds)}
                    {current.source?.name ? ` · источник: ${current.source.name}` : ''}
                  </div>
                  <div className="confirm-actions">
                    <button
                      type="button"
                      className="btn small primary disintegration-confirm-start"
                      disabled={busy || !amountValid}
                      onClick={() => void doStart()}
                    >ПОДТВЕРДИТЬ ЗАПУСК</button>
                    <button
                      type="button"
                      className="btn small disintegration-cancel"
                      disabled={busy}
                      onClick={() => setConfirming(false)}
                    >ОТМЕНА</button>
                  </div>
                </div>
              ) : (
                <button
                  type="button"
                  className="btn primary full disintegration-start"
                  disabled={busy || !current.canStart || !amountValid}
                  onClick={() => { setError(''); setConfirming(true); }}
                >ЗАПУСТИТЬ РАСЩЕПЛЕНИЕ</button>
              )}
            </div>
          )}

          {order && (
            <div className="disintegration-active">
              <div className="disintegration-active-head">
                <b>АКТИВНЫЙ ЗАКАЗ</b>
                <span className={`mini-tag ${order.paused ? 'amber' : 'sonar'}`}>
                  {order.paused
                    ? `ПАУЗА · ${disintegrationReasonLabel(order.pauseReason)}`
                    : 'В РАБОТЕ'}
                </span>
              </div>
              <div className="progress">
                <div
                  className="progress-fill sonar"
                  style={{ width: `${Math.min(100, Math.max(0, percent))}%` }}
                />
              </div>
              <div className="ship-kv">
                <span>Осталось</span>
                <b title={formatExact(order.remaining)}>
                  {formatUInt128(parseBigInt(order.remaining))} / {formatUInt128(orderInitial)}
                </b>
              </div>
              <div className="ship-kv">
                <span>Время</span>
                <b>~{formatCompactDuration(parseBigInt(order.remainingSeconds))}</b>
              </div>
              <div className="ship-kv">
                <span>Источник</span>
                <b>{current.source?.name ?? order.sourceEntityId}</b>
              </div>
              {error && <div className="overlay-error">{error}</div>}
              <button
                type="button"
                className="btn small danger full disintegration-stop"
                disabled={busy}
                onClick={() => void doStop()}
              >ОСТАНОВИТЬ</button>
            </div>
          )}
        </>
      )}
    </div>
  );
}
