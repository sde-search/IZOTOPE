import { useEffect, useMemo, useRef, useState } from 'react';
import { useAppStore } from '../store';
import { parseBigInt } from '../realtime/bigint';
import {
  computeEtaSeconds,
  formatFlowLine,
  planetPositionLabel,
  shipBadges,
  timeToEmptySeconds,
  timeToFullSeconds,
} from '../radar/shipStatusMath';
import { useShipProcessStatus } from '../hooks/useShipProcessStatus';
import { entityIconUrl } from '../api/icons';
import { GlyphTag } from './GlyphTag';
import { ShipNavSection } from './ShipNavSection';
import { ShipFuelSection } from './ShipFuelSection';
import { ShipProcessesSection } from './ShipProcessesSection';

/** Единый пульт «Состояние и управление кораблём»: статусы, навигация, топливо, активные процессы. */
export function ShipStatusPanel() {
  const entityId = useAppStore((s) => s.selectedEntityId);
  const objects = useAppStore((s) => s.objects);
  const radar = useAppStore((s) => s.radar);
  const fuel = useAppStore((s) => s.fuel);
  const clock = useAppStore((s) => s.clock);
  const timeOffsetMs = useAppStore((s) => s.timeOffsetMs);
  const mechanicVersion = useAppStore((s) => s.mechanicVersion);
  const pending = useAppStore((s) => s.pending);
  const saveMiningSettings = useAppStore((s) => s.saveMiningSettings);
  const aiControl = useAppStore((s) => s.aiControl);
  const stopCourse = useAppStore((s) => s.stopCourse);
  const setAudioCue = useAppStore((s) => s.setAudioCue);

  const [now, setNow] = useState(() => Date.now());
  const [busy, setBusy] = useState<string | null>(null);
  const lastDangerCueRef = useRef(0);

  useEffect(() => {
    const timer = setInterval(() => setNow(Date.now()), 1000);
    return () => clearInterval(timer);
  }, []);

  const owned = objects.length === 0 || Boolean(entityId && objects.some((item) => item.id === entityId));
  const { mining, construction, craft, ai, fetchedAt } = useShipProcessStatus(
    entityId,
    owned,
    mechanicVersion,
  );

  const observer = radar?.observer;
  const activeObject = objects.find((item) => item.id === entityId) ?? null;
  const shipName = activeObject?.displayName || activeObject?.name || observer?.displayName || entityId || '—';
  const shipType = activeObject?.templateName || observer?.templateName || '—';
  const shipGlyph = observer?.currentGlyph || activeObject?.glyph || null;
  const inTransit = Boolean(observer?.inTransit ?? fuel?.inTransit);
  const fillBig = parseBigInt(fuel?.protium ?? '0');
  const capacityBig = parseBigInt(fuel?.tankCapacity ?? '0');
  const cargoProtiumBig = parseBigInt(fuel?.cargoProtium ?? '0');
  const burnBig = parseBigInt(fuel?.burnPerHour ?? '0');
  const harvestBig = parseBigInt(fuel?.harvestPerHour ?? '0');
  const fuelEmpty = Boolean(fuel && capacityBig > 0n && fillBig === 0n);
  const lowFuel = capacityBig > 0n && fillBig * 100n < capacityBig * 15n;

  const channels = mining?.channels ?? [];
  const activeMining = channels.filter((channel) => channel.enabled);
  const focusMining = activeMining[0] ?? channels[0] ?? null;
  const miningActive = activeMining.length > 0;
  const craftOrder = craft?.order ?? null;
  const craftActive = Boolean(craftOrder);
  const constructionActive = Boolean(construction?.orders[0]);
  const aiProgram = Boolean(ai?.program);
  const aiRunning = Boolean(aiProgram && ai?.enabled && ai?.status !== 'paused');

  const planetLabel = planetPositionLabel(
    observer?.planetStatus ?? activeObject?.planetStatus,
    observer?.planetName ?? activeObject?.planetName,
  );
  const badges = useMemo(() => {
    const base = shipBadges({
      inTransit,
      fuelEmpty: inTransit && fuelEmpty,
      miningActive,
      craftActive,
      constructionActive,
      aiRunning,
    });
    if (!planetLabel) return base;
    return [...base, { id: 'planet', label: planetLabel, tone: 'sonar' as const }];
  }, [inTransit, fuelEmpty, miningActive, craftActive, constructionActive, aiRunning, planetLabel]);

  const serverNow = now + timeOffsetMs;
  const etaSeconds = useMemo(() => {
    if (observer?.inTransit && observer.estimatedArrivalUtc) {
      const arrival = Date.parse(observer.estimatedArrivalUtc);
      if (Number.isFinite(arrival)) {
        return BigInt(Math.max(0, Math.ceil((arrival - serverNow) / 1000)));
      }
    }
    return computeEtaSeconds(observer?.remainingDistance ?? '0', observer?.maxSpeed ?? 0);
  }, [observer?.inTransit, observer?.estimatedArrivalUtc, observer?.remainingDistance, observer?.maxSpeed, serverNow]);

  const driftSeconds = inTransit ? timeToEmptySeconds(fillBig, burnBig) : null;
  const refillSeconds = !inTransit ? timeToFullSeconds(capacityBig, fillBig, harvestBig) : null;
  const flowRate = inTransit ? burnBig : harvestBig;
  const flowLine = flowRate > 0n
    ? formatFlowLine(flowRate, inTransit ? 'burn' : 'harvest')
    : (inTransit ? 'Расход: 0/ч (0.00/тик)' : 'Сбор: 0/ч (0.00/тик)');

  useEffect(() => {
    if (!inTransit || burnBig <= 0n || fillBig <= 0n) return;
    const seconds = (fillBig * 3600n) / burnBig;
    if (seconds <= 7200n && Date.now() - lastDangerCueRef.current > 3500) {
      lastDangerCueRef.current = Date.now();
      setAudioCue('danger', 0.6);
    }
  }, [inTransit, burnBig, fillBig, setAudioCue]);

  const miningBusy = busy === 'mining' || pending.some((item) => item.label === 'Настройки добычи');
  const aiBusy = busy === 'ai';
  const stoppingPending = pending.some((item) => item.label === 'Остановка корабля');

  const toggleMining = async () => {
    if (!entityId || !focusMining) return;
    setBusy('mining');
    await saveMiningSettings({ entityId, enabled: !focusMining.enabled });
    setBusy(null);
  };

  const toggleAi = async () => {
    if (!entityId || !aiProgram) return;
    setBusy('ai');
    await aiControl(entityId, aiRunning ? 'pause' : 'resume');
    setBusy(null);
  };

  return (
    <section className="dock-panel ship-status-panel" aria-label="Состояние и управление кораблём">
      <div className="ship-identity">
        {entityId && (
          <img
            className="ship-identity-icon pixelated"
            src={entityIconUrl(entityId)}
            width={32}
            height={32}
            alt=""
          />
        )}
        <div className="ship-identity-text">
          <b className="ship-identity-name">{shipName}</b>
          <span className="ship-identity-meta mono">
            {shipType}
            {shipGlyph ? <> · <GlyphTag glyph={shipGlyph} /></> : null}
          </span>
        </div>
      </div>
      <div className="panel-head">
        <span className="panel-index">02</span>
        <span>СОСТОЯНИЕ И УПРАВЛЕНИЕ</span>
      </div>

      <div className="ship-status-badges">
        {badges.map((badge) => (
          <span key={badge.id} className={`status-badge ${badge.tone}`}>{badge.label}</span>
        ))}
      </div>

      <ShipNavSection
        observer={observer ?? null}
        clockTurn={clock?.currentTurn ?? null}
        inTransit={inTransit}
        etaSeconds={etaSeconds}
        busy={!entityId || stoppingPending}
        aiRunning={aiRunning}
        onStop={entityId ? () => stopCourse(entityId) : undefined}
        onPauseAi={entityId ? () => aiControl(entityId, 'pause') : undefined}
      />
      <ShipFuelSection
        fuel={fuel}
        inTransit={inTransit}
        fillBig={fillBig}
        capacityBig={capacityBig}
        cargoProtiumBig={cargoProtiumBig}
        lowFuel={lowFuel}
        driftSeconds={driftSeconds}
        refillSeconds={refillSeconds}
        flowLine={flowLine}
      />
      <ShipProcessesSection
        mining={mining}
        construction={construction}
        craft={craft}
        ai={ai}
        fetchedAt={fetchedAt}
        now={now}
        miningBusy={miningBusy}
        aiBusy={aiBusy}
        onToggleMining={() => void toggleMining()}
        onToggleAi={() => void toggleAi()}
      />
    </section>
  );
}
