import { useState } from 'react';
import type { FuelState } from '../api/types';
import { formatExact, parseBigInt } from '../realtime/bigint';
import { SubstanceName } from './SubstanceName';

interface Props {
  fuel: Pick<FuelState, 'protium' | 'cargoProtium'> | null | undefined;
  aiRunning?: boolean;
  submitting?: boolean;
  onConfirm: (pauseAi: boolean) => void;
  onCancel: () => void;
}

/** Встроенное подтверждение экстренной остановки корабля с точным расходом топлива. */
export function StopShipConfirm({
  fuel,
  aiRunning = false,
  submitting = false,
  onConfirm,
  onCancel,
}: Props) {
  const [pauseAi, setPauseAi] = useState(true);
  const fill = fuel ? parseBigInt(fuel.protium) : null;
  const burned = fill != null ? fill / 2n : 0n;
  const remaining = fill != null ? fill - burned : 0n;
  const cargoProtium = formatExact(fuel?.cargoProtium ?? '0');

  return (
    <div className="stop-confirm" role="alertdialog" aria-label="Подтверждение остановки корабля">
      <div className="stop-confirm-title">Остановка корабля</div>
      {fill == null ? (
        <p className="stop-confirm-text">
          Нет данных о топливе — курс будет снят, расход уточнится после подтверждения.
        </p>
      ) : fill > 0n ? (
        <>
          <p className="stop-confirm-text">
            Сгорит 50% <SubstanceName ledgerId={101} fallbackName="Protium" /> в баке:{' '}
            <b>{formatExact(burned)}</b> из {formatExact(fill)} → превратится в{' '}
            <SubstanceName ledgerId={216} fallbackName="Слаг" /> в трюме. В баке останется{' '}
            <b>{formatExact(remaining)}</b>.
          </p>
          <p className="stop-confirm-sub">
            Запас в трюме ({cargoProtium}) не пострадает. После остановки корабль перейдёт в стоянку
            и начнёт копить топливо заново.
          </p>
        </>
      ) : (
        <p className="stop-confirm-text">Бак пуст — курс будет снят без потери топлива.</p>
      )}
      {aiRunning && (
        <div className="stop-confirm-ai">
          <div className="stop-confirm-ai-hint">
            ИИ активен — после остановки он может снова отправить корабль в путь
          </div>
          <label className="stop-confirm-ai-check">
            <input
              type="checkbox"
              checked={pauseAi}
              disabled={submitting}
              onChange={(event) => setPauseAi(event.target.checked)}
            />
            Также поставить ИИ на паузу
          </label>
        </div>
      )}
      <div className="stop-confirm-actions">
        <button
          type="button"
          className="btn small ghost"
          disabled={submitting}
          onClick={onCancel}
        >ОТМЕНА</button>
        <button
          type="button"
          className="btn small stop-confirm-btn"
          disabled={submitting}
          onClick={() => onConfirm(aiRunning && pauseAi)}
        >{submitting ? 'ОСТАНОВКА…' : 'ПОДТВЕРДИТЬ ОСТАНОВКУ'}</button>
      </div>
    </div>
  );
}
