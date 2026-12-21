import { useEffect, useRef } from 'react';
import { pendingTable, useAppStore } from './store';
import { RealtimeManager, type ConnectionStatus, type RealtimeEnvelope, type TickBundleEnvelope } from './realtime/signalr';
import { TopBar } from './components/TopBar';
import { WindowLayer } from './components/WindowLayer';
import { RadarTargetOverlay } from './components/RadarTargetOverlay';
import { ScannerToast } from './components/ScannerToast';
import { LoginScreen } from './components/LoginScreen';
import { SoundEngine } from './audio/SoundEngine';

export function App() {
  const sessionMe = useAppStore((s) => s.sessionMe);
  const sessionLoading = useAppStore((s) => s.sessionLoading);
  const selectedEntityId = useAppStore((s) => s.selectedEntityId);
  const managerRef = useRef<RealtimeManager | null>(null);
  const soundRef = useRef<SoundEngine | null>(null);

  useEffect(() => {
    void useAppStore.getState().initSession();
  }, []);

  useEffect(() => {
    const onResize = () => useAppStore.getState().syncWindowsViewport();
    window.addEventListener('resize', onResize);
    return () => window.removeEventListener('resize', onResize);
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

  return (
    <div className="bridge-app">
      <TopBar />
      <WindowLayer />
      <RadarTargetOverlay />
      <ScannerToast />
      <div className="crt-scanlines" aria-hidden="true" />
      <div className="crt-vignette" aria-hidden="true" />
    </div>
  );
}
