import type { FuelState } from '../api/types';
import { formatExact, formatUInt128 } from '../realtime/bigint';
import { formatShortDuration } from '../radar/shipStatusMath';
import { SubstanceName } from './SubstanceName';

interface Props {
  fuel: FuelState | null;
  inTransit: boolean;
  fillBig: bigint;
  capacityBig: bigint;
  cargoProtiumBig: bigint;
  lowFuel: boolean;
  driftSeconds: bigint | null;
  refillSeconds: bigint | null;
  flowLine: string;
}

export function ShipFuelSection({
  fuel,
  inTransit,
  fillBig,
  capacityBig,
  cargoProtiumBig,
  lowFuel,
  driftSeconds,
  refillSeconds,
  flowLine,
}: Props) {
  const percent = capacityBig > 0n
    ? Math.min(100, Number((fillBig * 1000n) / capacityBig) / 10)
    : 0;

  return (
    <div className="ship-section ship-fuel-section">
      <div className="ship-section-head">ТОПЛИВО · <SubstanceName ledgerId={101} fallbackName="Protium" showId /></div>
      <div className="ship-kv">
        <span>Бак</span>
        <b title={`${formatExact(fillBig)} / ${formatExact(capacityBig)}`}>
          {formatUInt128(fillBig)} / {formatUInt128(capacityBig)}
        </b>
      </div>
      <div className="progress thin">
        <div className={`progress-fill ${lowFuel ? 'danger' : 'sonar'}`} style={{ width: `${percent}%` }} />
      </div>
      <div className={`ship-flow ${inTransit ? 'amber' : 'sonar'}`}>{flowLine}</div>
      <div className={`ship-kv ${lowFuel && inTransit ? 'danger-text' : ''}`}>
        <span>{inTransit ? 'До дрейфа' : 'До полного бака'}</span>
        <b>
          {inTransit
            ? (driftSeconds == null ? '—' : formatShortDuration(driftSeconds))
            : (refillSeconds == null ? '—' : formatShortDuration(refillSeconds))}
        </b>
      </div>
      {lowFuel && <div className="ship-warning">НИЗКИЙ ЗАПАС ТОПЛИВА · РИСК ДРЕЙФА</div>}
      <div className="ship-hint-line">
        В трюме: {formatUInt128(cargoProtiumBig)} <SubstanceName ledgerId={101} fallbackName="Protium" />{fuel ? '' : ' · нет данных'}
      </div>
    </div>
  );
}
