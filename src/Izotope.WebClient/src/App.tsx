import { useCallback, useEffect, useRef } from 'react';
import { pendingTable, useAppStore } from './store';
import { RealtimeManager, type ConnectionStatus, type RealtimeEnvelope, type TickBundleEnvelope } from './realtime/signalr';
import { TopBar } from './components/TopBar';
import { FleetDock } from './components/FleetDock';
import { AntennaSwitch } from './components/AntennaSwitch';
import { PolarRadarCanvas } from './components/PolarRadarCanvas';
import { ProtiumSplitter } from './components/ProtiumSplitter';
import { CargoPanel } from './components/CargoPanel';
import { EventConsole } from './components/EventConsole';
import { Oscilloscope } from './components/Oscilloscope';
import { LoginScreen } from './components/LoginScreen';
import { BlueprintOverlay } from './components/BlueprintOverlay';
import { AiOverlay } from './components/AiOverlay';
import { SoundEngine } from './audio/SoundEngine';

export function App() {
  const sessionMe = useAppStore((s) => s.sessionMe);
  const sessionLoading = useAppStore((s) => s.sessionLoading);
  const selectedEntityId = useAppStore((s) => s.selectedEntityId);
  const radar = useAppStore((s) => s.radar);
  const fuel = useAppStore((s) => s.fuel);
  const pending = useAppStore((s) => s.pending);
  const highlightGlyph = useAppStore((s) => s.highlightGlyph);
  const overlay = useAppStore((s) => s.overlay);
  const audioCue = useAppStore((s) => s.audioCue);
  const managerRef = useRef<RealtimeManager | null>(null);
  const soundRef = useRef<SoundEngine | null>(null);

  const serverNow = useCallback(() => Date.now() + useAppStore.getState().timeOffsetMs, []);

  useEffect(() => {
    void useAppStore.getState().initSession();
  }, []);

  useEffect(() => {
    const engine = new SoundEngine();
    soundRef.current = engine;
    const initial = useAppStore.getState();
    engine.setMuted(initial.soundMuted);
    engine.setVolume(initial.soundVolume);

    const startAudio = () => {
      engine.start();
      window.removeEventListener('pointerdown', startAudio);
      window.removeEventListener('keydown', startAudio);
    };
    window.addEventListener('pointerdown', startAudio);
    window.addEventListener('keydown', startAudio);

    const unsubscribe = useAppStore.subscribe((state, prev) => {
      if (state.soundMuted !== prev.soundMuted) engine.setMuted(state.soundMuted);
      if (state.soundVolume !== prev.soundVolume) engine.setVolume(state.soundVolume);
      if (state.audioCue && state.audioCue !== prev.audioCue) {
        engine.trigger(state.audioCue.kind, state.audioCue.strength ?? 1);
      }
    });

    return () => {
      window.removeEventListener('pointerdown', startAudio);
      window.removeEventListener('keydown', startAudio);
      unsubscribe();
      engine.dispose();
      soundRef.current = null;
    };
  }, []);

  useEffect(() => {
    if (!sessionMe) return;
    const store = useAppStore.getState();
    const manager = new RealtimeManager({
      onStatus: (status: ConnectionStatus, detail?: string) => {
        useAppStore.getState().setConnection(status, detail);
      },
      onEnvelope: (envelope: RealtimeEnvelope) => {
        useAppStore.getState().handleEnvelope(envelope);
      },
      onClockTick: (bundle: TickBundleEnvelope) => {
        useAppStore.getState().handleTickBundle(bundle);
      },
      onResyncRequired: () => {
        void useAppStore.getState().refreshAll();
      },
      onTimeSync: (offsetMs: number, rttMs: number) => {
        useAppStore.getState().setTimeSync(offsetMs, rttMs);
      },
    });
    managerRef.current = manager;
    void manager.start().then(async () => {
      const current = useAppStore.getState();
      await current.refreshAll();
      const id = useAppStore.getState().selectedEntityId;
      if (id) void manager.subscribeEntity(id);
    });

    const timer = setInterval(() => {
      const state = useAppStore.getState();
      void state.refreshClock();
      void state.refreshRadar();
      void state.refreshFuel();
      void state.refreshCargo();
      void state.refreshAntenna();
    }, 5000);
    const slowTimer = setInterval(() => {
      const state = useAppStore.getState();
      void state.refreshOverview();
      void state.refreshObjects();
      void state.loadEvents();
      void state.refreshEntityDetails();
    }, 15_000);
    const pendingTimer = setInterval(() => {
      const expired = pendingTable.expire();
      if (expired.length > 0) useAppStore.getState().syncPending();
    }, 1000);

    return () => {
      clearInterval(timer);
      clearInterval(slowTimer);
      clearInterval(pendingTimer);
      manager.stop();
      managerRef.current = null;
      void store;
    };
  }, [sessionMe?.playerId]);

  useEffect(() => {
    if (!selectedEntityId) return;
    void managerRef.current?.subscribeEntity(selectedEntityId);
  }, [selectedEntityId, sessionMe?.playerId]);

  if (sessionLoading && !sessionMe) {
    return (
      <div className="boot-screen">
        <div className="boot-mark">IZOTOPE</div>
        <div className="boot-sub">Калибровка мостика…</div>
      </div>
    );
  }
  if (!sessionMe) return <LoginScreen />;

  const radarBusy = pending.some((item) =>
    ['Курс по глифу', 'Курс по азимуту', 'Импульс сканера', 'Сообщение в эфир'].includes(item.label));

  return (
    <div className="bridge-app">
      <div className="crt-scanlines" aria-hidden="true" />
      <div className="crt-vignette" aria-hidden="true" />
      <TopBar />
      <main className="bridge-main">
        <aside className="dock-left">
          <FleetDock />
          <AntennaSwitch />
        </aside>
        <section className="center-stage">
          {overlay === 'bridge' ? (
            <PolarRadarCanvas
              snapshot={radar}
              fuel={fuel}
              serverNow={serverNow}
              highlightGlyph={highlightGlyph}
              pending={pending.length > 0}
              busy={radarBusy}
              onCourse={(glyph) => void useAppStore.getState().setCourse(glyph)}
              onHeading={(deg, hours) => void useAppStore.getState().setHeading(deg, hours)}
              onPulse={(start, end) => void useAppStore.getState().sendPulse(start, end)}
              onChat={(start, end, message) => void useAppStore.getState().sendChat(message, start, end)}
            />
          ) : overlay === 'blueprints' ? (
            <BlueprintOverlay />
          ) : (
            <AiOverlay />
          )}
        </section>
        <aside className="dock-right">
          <ProtiumSplitter />
          <CargoPanel />
        </aside>
      </main>
      <footer className="bottom-dock">
        <Oscilloscope cue={audioCue} />
        <EventConsole />
      </footer>
    </div>
  );
}
