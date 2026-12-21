import type { ReactNode } from 'react';
import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it } from 'vitest';
import type { FuelState, PolarObserver } from '../api/types';
import type { RadarTarget } from '../radar/radarTypes';
import { computeEtaSeconds, formatEta } from '../radar/shipStatusMath';
import { formatBearingDistance, planFlightFuel } from '../radar/contactMath';
import { formatUInt128 } from '../realtime/bigint';
import { useAppStore } from '../store';
import { RadarHoverCard } from './RadarHoverCard';

let root: ReturnType<typeof createRoot> | null = null;
let container: HTMLDivElement | null = null;
const previous = useAppStore.getState();

const observer: PolarObserver = {
  entityId: '33720',
  displayName: 'SHP-26XR',
  templateName: 'Ship',
  currentGlyph: 'g-self',
  inTransit: false,
  courseMode: 'idle',
  speed: 0,
  maxSpeed: 7,
  speedUnit: 'ед./ч',
  remainingDistance: '0',
  antenna: { mode: 'transmit', online: true, offlineUntilTurn: 0, listening: false, exposed: true },
};

const fuel = {
  protium: '1000',
  tankCapacity: '5000',
  cargoProtium: '0',
  slag: '0',
  inTransit: false,
  antennaMode: 'transmit',
  burnPerHour: '10',
  harvestPerHour: '0',
  burnSubstance: 101,
  wasteSubstance: 216,
  harvestSubstance: 302,
  harvestRadius: 0,
  massMode: 'total',
  mass: '100',
  totalMass: '100',
  cargoMass: '0',
  modifiers: 0,
} as unknown as FuelState;

const starTarget: RadarTarget = {
  kind: 'contact',
  entityId: '33986',
  glyph: '⟨star-glyph⟩',
  bearingDeg: 90,
  distance: 700,
  label: 'Star',
  source: 'charted',
  name: 'Мигро',
  primaryColor: '#f0b46a',
  accentColor: '#8fa6bc',
  hasRings: false,
};

beforeEach(() => {
  (globalThis as unknown as { IS_REACT_ACT_ENVIRONMENT: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
  container = document.createElement('div');
  document.body.appendChild(container);
  root = createRoot(container);
  useAppStore.setState({ objects: [], substancesById: {} });
});

afterEach(async () => {
  if (root) await act(async () => root!.unmount());
  root = null;
  container?.remove();
  container = null;
  useAppStore.setState(previous);
});

async function renderCard(target: RadarTarget, extraRows?: ReactNode[]) {
  await act(async () => {
    root!.render(
      <RadarHoverCard
        target={target}
        x={120}
        y={80}
        observer={observer}
        fuel={fuel}
        bounds={{ width: 400, height: 300 }}
        extraRows={extraRows}
      />,
    );
  });
}

describe('RadarHoverCard', () => {
  it('shows name, icon, type, ETA, fuel verdict and geometry without clicking', async () => {
    await renderCard(starTarget, [<span key="extra">Строка расширения</span>]);
    const text = container!.textContent ?? '';
    expect(text).toContain('Мигро');
    expect(text).toContain('Звезда');
    expect(container!.querySelector('.hover-card-icon')?.getAttribute('src')).toBe('/api/icon/33986');
    const eta = computeEtaSeconds(BigInt(700), 7);
    expect(text).toContain(formatEta(eta));
    const plan = planFlightFuel(fuel, eta);
    expect(text).toContain(formatUInt128(plan.needed));
    expect(text).toContain(plan.text);
    expect(text).toContain(formatBearingDistance(700, 90, 'ед./ч'));
    expect(text).toContain('Строка расширения');
  });

  it('shows transfer verdict when tank has insufficient but cargo can cover', async () => {
    const transferFuel = { ...fuel, protium: '0', cargoProtium: '1500' };
    await act(async () => {
      root!.render(
        <RadarHoverCard
          target={starTarget}
          x={10}
          y={10}
          observer={observer}
          fuel={transferFuel}
          bounds={{ width: 300, height: 200 }}
        />,
      );
    });
    expect(container!.textContent).toContain('Нужна перекачка из трюма +1 000');
  });

  it('shows shortage verdict when neither tank nor cargo covers flight', async () => {
    const dryFuel = { ...fuel, protium: '0', cargoProtium: '0' };
    await act(async () => {
      root!.render(
        <RadarHoverCard target={starTarget} x={10} y={10} observer={observer} fuel={dryFuel} />,
      );
    });
    expect(container!.textContent).toContain('НЕ ХВАТИТ — ДРЕЙФ');
  });

  it('marks active ship as Активный объект', async () => {
    const selfTarget: RadarTarget = {
      ...starTarget,
      entityId: '33720',
      source: 'own',
      label: 'Ship',
      name: 'SHP-26XR',
    };
    await renderCard(selfTarget);
    expect(container!.textContent).toContain('Активный объект');
    expect(container!.textContent).toContain('Свой корабль');
  });

  it('masks unknown passive contact without icon, name or color leak', async () => {
    const unknown: RadarTarget = {
      kind: 'contact',
      entityId: '500',
      glyph: '⟨unknown⟩',
      bearingDeg: 0,
      distance: 100,
      label: 'unknown',
      source: 'passive',
      name: 'Секретное имя',
      primaryColor: '#ff00ff',
    };
    await renderCard(unknown);
    const text = container!.textContent ?? '';
    expect(text).toContain('Неизвестный контакт');
    expect(text).not.toContain('Секретное имя');
    expect(container!.querySelector('.hover-card-icon')).toBeNull();
    expect(container!.querySelector('.hover-card-neutral')).not.toBeNull();
  });
});
