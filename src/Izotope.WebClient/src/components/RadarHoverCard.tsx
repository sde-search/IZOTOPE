import type { ReactNode } from 'react';
import type { FuelState, PolarObserver } from '../api/types';
import type { RadarTarget } from '../radar/radarTypes';
import { computeEtaSeconds, formatEta } from '../radar/shipStatusMath';
import { formatBearingDistance, planFlightFuel } from '../radar/contactMath';
import { formatOrbitSummary } from '../radar/orbitInterpolation';
import { formatUInt128 } from '../realtime/bigint';
import { entityIconUrl } from '../api/icons';
import { shortGlyph } from '../utils/glyphFormat';
import { useAppStore } from '../store';
import { SubstanceName } from './SubstanceName';

export interface RadarHoverSection {
  id: string;
  title?: string;
  content: ReactNode;
}

interface Props {
  target: RadarTarget;
  x: number;
  y: number;
  observer: PolarObserver | null;
  fuel: FuelState | null;
  bounds?: { width: number; height: number };
  extraRows?: ReactNode[];
  extraSections?: RadarHoverSection[];
}

function typeLabel(target: RadarTarget, masked: boolean): string {
  if (masked) return 'Неизвестный контакт';
  if (target.kind === 'echo') return 'Эхо';
  const kind = (target.label || '').toLowerCase();
  if (target.source === 'own') {
    return kind.includes('base') || kind.includes('module') ? 'Своя постройка' : 'Свой корабль';
  }
  if (kind.includes('star')) return 'Звезда';
  if (kind.includes('planet') || kind.includes('gas')) return 'Планета';
  if (kind.includes('base') || kind.includes('station') || kind.includes('module')) return 'Постройка';
  return target.label || 'Контакт';
}

/** Расширяемая hover-карточка объекта карты: без клика, без HTTP-запросов на движение мыши. */
export function RadarHoverCard({
  target, x, y, observer, fuel, bounds, extraRows, extraSections,
}: Props) {
  const objects = useAppStore((s) => s.objects);
  const masked = target.kind === 'contact' && (target.label || '').trim().toLowerCase() === 'unknown';
  const ownObject = target.entityId ? objects.find((item) => item.id === target.entityId) ?? null : null;
  const displayName = masked
    ? 'Неизвестный контакт'
    : (target.name?.trim()
      || ownObject?.displayName
      || ownObject?.name
      || (target.kind === 'echo' ? 'Эхо' : target.label || 'Объект'));
  const badge = typeLabel(target, masked);
  const isSelf = Boolean(target.entityId && observer?.entityId === target.entityId);
  const showIcon = Boolean(target.entityId) && !masked;
  const distanceBig = BigInt(Math.max(0, Math.round(Number.isFinite(target.distance) ? target.distance : 0)));
  const etaSeconds = computeEtaSeconds(distanceBig, observer?.maxSpeed ?? 0);
  const fuelPlan = planFlightFuel(fuel, etaSeconds);
  const geometry = formatBearingDistance(
    target.distance,
    target.bearingDeg,
    observer?.speedUnit ?? 'ед./ч',
  );
  const width = Math.max(240, bounds?.width ?? 360);
  const height = Math.max(180, bounds?.height ?? 260);
  const cardWidth = 276;
  const cardHeight = 168;
  const left = Math.max(8, Math.min(x + 12, width - cardWidth - 8));
  const top = Math.max(8, Math.min(y - 12, height - cardHeight - 8));

  const sections: RadarHoverSection[] = [
    {
      id: 'flight',
      title: 'ПЕРЕЛЁТ',
      content: (
        <>
          {isSelf && <div className="hover-card-self">Активный объект</div>}
          <div className="hover-card-row">
            <span>ETA</span>
            <b className="hover-card-eta">{formatEta(etaSeconds)}</b>
          </div>
          <div className="hover-card-row hover-card-fuel-row">
            <span>
              Топливо: {formatUInt128(fuelPlan.needed)}{' '}
              <SubstanceName ledgerId={101} fallbackName="Protium" showId />
            </span>
            <b className={`hover-fuel-status ${fuelPlan.status}`}>{fuelPlan.text}</b>
          </div>
        </>
      ),
    },
    {
      id: 'geometry',
      title: 'ПЕЛЕНГ И ДИСТАНЦИЯ',
      content: (
        <>
          <div className="hover-card-geometry mono">{geometry}</div>
          {target.orbit && (
            <div className="hover-card-row hover-card-orbit-row">
              <span>Орбита: {formatOrbitSummary(target.orbit)}</span>
            </div>
          )}
          {observer?.targetEntityId && (
            <div className="hover-card-row hover-card-follow-row">
              <span>Сопровождение цели: {observer.targetName || observer.targetEntityId}</span>
            </div>
          )}
        </>
      ),
    },
  ];

  return (
    <div
      className="radar-hover-card"
      role="tooltip"
      style={{ left, top }}
      data-hover-kind={target.kind}
    >
      <div className="hover-card-head">
        {showIcon ? (
          <img
            className="hover-card-icon pixelated"
            src={entityIconUrl(target.entityId!)}
            width={24}
            height={24}
            alt=""
          />
        ) : (
          <span className="hover-card-neutral" aria-hidden="true" />
        )}
        <div className="hover-card-identity">
          <b className="hover-card-name">{displayName}</b>
          <span className="hover-card-meta mono">
            <span className="hover-card-type">{badge}</span>
            <span title={target.glyph}>{shortGlyph(target.glyph)}</span>
          </span>
        </div>
      </div>

      {sections.map((section) => (
        <section className="hover-card-section" key={section.id} data-section={section.id}>
          {section.title && <div className="hover-card-section-title">{section.title}</div>}
          {section.content}
        </section>
      ))}

      {extraRows && extraRows.length > 0 && (
        <section className="hover-card-section" data-section="extra">
          {extraRows.map((row, index) => (
            <div className="hover-card-row" key={index}>{row}</div>
          ))}
        </section>
      )}

      {extraSections?.map((section) => (
        <section className="hover-card-section" key={section.id} data-section={section.id}>
          {section.title && <div className="hover-card-section-title">{section.title}</div>}
          {section.content}
        </section>
      ))}
    </div>
  );
}
