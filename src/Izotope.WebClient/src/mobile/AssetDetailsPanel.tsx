import type { ReactNode } from 'react';
import type { OwnedObject } from '../api/types';
import { formatExact, formatUInt128, parseBigInt } from '../realtime/bigint';
import { formatShortDuration, timeToEmptySeconds } from '../radar/shipStatusMath';
import { GlyphCopyButton } from './GlyphCopyButton';
import { MiningDetails } from './MiningDetails';
import { formatDateTime, type AssetDetails, type LiveAssetData } from './monitorModel';

interface AssetDetailsPanelProps {
  object: OwnedObject;
  live?: LiveAssetData;
  details?: AssetDetails;
}

function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section className="mob-detail-section">
      <div className="mob-section-label">{title}</div>
      {children}
    </section>
  );
}

function ErrorNote({ error }: { error?: string }) {
  if (!error) return null;
  return <div className="mob-error-inline">{error}</div>;
}

function NoData({ error, loading }: { error?: string; loading: boolean }) {
  if (error) return <div className="mob-error-inline">{error}</div>;
  return <div className="mob-muted">{loading ? 'загрузка…' : 'нет данных'}</div>;
}

export function AssetDetailsPanel({ object, live, details }: AssetDetailsPanelProps) {
  const loading = details?.loading ?? true;
  const radar = details?.radar ?? live?.radar;
  const polarAntenna = radar?.observer.antenna;
  const antenna = details?.antenna;
  const antennaError = details?.errors?.antenna ?? details?.errors?.radar ?? live?.radarError;
  const fuel = details?.fuel;
  const fuelError = details?.errors?.fuel;
  const cargo = details?.cargo;
  const cargoError = details?.errors?.cargo;
  const entity = details?.entity;
  const entityError = details?.errors?.entity;

  const online = polarAntenna?.online ?? antenna?.online ?? null;
  const listening = polarAntenna?.listening ?? null;
  const exposed = polarAntenna?.exposed ?? null;
  const antennaMode = polarAntenna?.mode ?? antenna?.mode ?? null;
  const offlineUntilUtc = antenna?.offlineUntilUtc ?? null;

  const fuelEmpty = fuel != null && parseBigInt(fuel.protium) <= 0n;
  const timeToEmpty = fuel ? timeToEmptySeconds(fuel.protium, fuel.burnPerHour) : null;

  return (
    <div className="mob-details">
      <Section title="ГЛИФ">
        <div className="mob-glyph-full mono">{object.glyph}</div>
        <div className="mob-glyph-actions">
          <GlyphCopyButton glyph={object.glyph} />
        </div>
      </Section>

      <Section title="АНТЕННА">
        {antennaMode || antenna ? (
          <>
            <div>Режим: <span className="mono">{antennaMode ?? '—'}</span></div>
            <div>
              Онлайн: {online == null ? '—' : online ? 'да' : 'нет'}
              {' · '}Приём: {listening == null ? '—' : listening ? 'да' : 'нет'}
              {' · '}Засветка: {exposed == null ? '—' : exposed ? 'да' : 'нет'}
            </div>
            <div>
              Перестройка до: <span className="mono">
                {offlineUntilUtc ? formatDateTime(offlineUntilUtc) : (online === false && polarAntenna ? `ход #${polarAntenna.offlineUntilTurn}` : '—')}
              </span>
            </div>
            <ErrorNote error={antennaError} />
          </>
        ) : (
          <NoData error={antennaError} loading={loading} />
        )}
      </Section>

      <Section title="ТОПЛИВО">
        {fuel ? (
          <>
            <div>
              Бак: <b className="mono" title={formatExact(fuel.protium)}>{formatUInt128(fuel.protium)}</b>
              {' / '}<span className="mono" title={formatExact(fuel.tankCapacity)}>{formatUInt128(fuel.tankCapacity)}</span>
            </div>
            <div>
              Протий в трюме: <span className="mono" title={formatExact(fuel.cargoProtium)}>{formatUInt128(fuel.cargoProtium)}</span>
              {' · '}Шлак: <span className="mono" title={formatExact(fuel.slag)}>{formatUInt128(fuel.slag)}</span>
            </div>
            <div>
              Расход: <span className="mono" title={formatExact(fuel.burnPerHour)}>{formatUInt128(fuel.burnPerHour)}</span>/ч
              {' · '}Сбор: <span className="mono" title={formatExact(fuel.harvestPerHour)}>{formatUInt128(fuel.harvestPerHour)}</span>/ч
            </div>
            <div>
              Масса: <span className="mono" title={formatExact(fuel.mass)}>{formatUInt128(fuel.mass)}</span>
              {' · '}Общая: <span className="mono" title={formatExact(fuel.totalMass)}>{formatUInt128(fuel.totalMass)}</span>
              {' · '}Груз: <span className="mono" title={formatExact(fuel.cargoMass)}>{formatUInt128(fuel.cargoMass)}</span>
            </div>
            {fuel.inTransit && fuelEmpty && <div className="mob-warning">ВНИМАНИЕ: бак пуст — корабль дрейфует</div>}
            {timeToEmpty !== null && (
              <div>До дрейфа: <span className="mono">{formatShortDuration(timeToEmpty)}</span></div>
            )}
            <ErrorNote error={fuelError} />
          </>
        ) : (
          <NoData error={fuelError} loading={loading} />
        )}
      </Section>

      <Section title="ТРЮМ">
        {cargo ? (
          <>
            <div>
              Занято: <b className="mono" title={formatExact(cargo.used)}>{formatUInt128(cargo.used)}</b>
              {' / '}<span className="mono" title={formatExact(cargo.capacity)}>{formatUInt128(cargo.capacity)}</span>
              {cargo.overCapacity && <span className="mob-warning"> · ПЕРЕПОЛНЕНИЕ</span>}
            </div>
            {cargo.lines.length === 0 ? (
              <div className="mob-muted">трюм пуст</div>
            ) : (
              <ul className="mob-list">
                {cargo.lines.map((line) => (
                  <li key={line.ledgerId}>
                    <span>{line.name}</span>
                    <span className="mono" title={formatExact(line.amount)}>{formatUInt128(line.amount)}</span>
                  </li>
                ))}
              </ul>
            )}
            <ErrorNote error={cargoError} />
          </>
        ) : (
          <NoData error={cargoError} loading={loading} />
        )}
      </Section>

      <Section title="СОСТАВ (ПРОЕКТНЫЙ)">
        {entity ? (
          <>
            <div>Общая масса: <span className="mono" title={formatExact(entity.totalMass)}>{formatUInt128(entity.totalMass)}</span></div>
            {entity.composition.length === 0 ? (
              <div className="mob-muted">нет данных</div>
            ) : (
              <ul className="mob-list">
                {entity.composition.map((row) => (
                  <li key={row.ledgerId}>
                    <span>{row.name}</span>
                    <span className="mono" title={formatExact(row.amount)}>{formatUInt128(row.amount)}</span>
                  </li>
                ))}
              </ul>
            )}
            <ErrorNote error={entityError} />
          </>
        ) : (
          <NoData error={entityError} loading={loading} />
        )}
      </Section>

      {object.hasMining && <MiningDetails details={details} live={live} />}
    </div>
  );
}
