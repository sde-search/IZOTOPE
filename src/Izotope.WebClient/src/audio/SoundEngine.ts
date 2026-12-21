export type SoundCueKind = 'wave' | 'echo' | 'comms' | 'alert' | 'ui' | 'danger';

type AudioContextCtor = typeof AudioContext;

function resolveAudioContext(): AudioContextCtor | null {
  if (typeof window === 'undefined') return null;
  const candidate = window.AudioContext
    ?? (window as unknown as { webkitAudioContext?: AudioContextCtor }).webkitAudioContext;
  return candidate ?? null;
}

/**
 * Procedural soundscape on pure Web Audio API (no external files).
 * Drone starts only after a user gesture (Autoplay Policy) via start().
 */
export class SoundEngine {
  private ctx: AudioContext | null = null;
  private master: GainNode | null = null;
  private droneGain: GainNode | null = null;
  private noiseSource: AudioBufferSourceNode | null = null;
  private noiseBuffer: AudioBuffer | null = null;
  private started = false;
  private muted = false;
  private volume = 0.45;
  private disposed = false;

  get isStarted(): boolean {
    return this.started;
  }

  setVolume(volume: number): void {
    this.volume = Math.max(0, Math.min(1, Number.isFinite(volume) ? volume : 0));
    this.applyMasterGain();
  }

  setMuted(muted: boolean): void {
    this.muted = muted;
    this.applyMasterGain();
  }

  private applyMasterGain(): void {
    if (!this.ctx || !this.master) return;
    const target = this.muted ? 0 : this.volume;
    try {
      this.master.gain.setTargetAtTime(target, this.ctx.currentTime, 0.05);
    } catch {
      this.master.gain.value = target;
    }
  }

  /** Must be called from a user gesture (first pointerdown/keydown). */
  start(): void {
    if (this.disposed || this.started) return;
    const Ctor = resolveAudioContext();
    if (!Ctor) return;
    try {
      const ctx = new Ctor();
      this.ctx = ctx;
      const master = ctx.createGain();
      master.gain.value = 0;
      master.connect(ctx.destination);
      this.master = master;

      const droneGain = ctx.createGain();
      droneGain.gain.value = 0.55;
      droneGain.connect(master);
      this.droneGain = droneGain;

      // Low detuned drone pair through a slowly moving lowpass filter.
      const filter = ctx.createBiquadFilter();
      filter.type = 'lowpass';
      filter.frequency.value = 180;
      filter.Q.value = 1.1;
      filter.connect(droneGain);

      const oscA = ctx.createOscillator();
      oscA.type = 'sawtooth';
      oscA.frequency.value = 43.65;
      const gainA = ctx.createGain();
      gainA.gain.value = 0.12;
      oscA.connect(gainA).connect(filter);
      oscA.start();

      const oscB = ctx.createOscillator();
      oscB.type = 'triangle';
      oscB.frequency.value = 65.41;
      oscB.detune.value = -7;
      const gainB = ctx.createGain();
      gainB.gain.value = 0.07;
      oscB.connect(gainB).connect(filter);
      oscB.start();

      const sub = ctx.createOscillator();
      sub.type = 'sine';
      sub.frequency.value = 21.5;
      const gainSub = ctx.createGain();
      gainSub.gain.value = 0.13;
      sub.connect(gainSub).connect(droneGain);
      sub.start();

      const lfo = ctx.createOscillator();
      lfo.type = 'sine';
      lfo.frequency.value = 0.045;
      const lfoGain = ctx.createGain();
      lfoGain.gain.value = 85;
      lfo.connect(lfoGain).connect(filter.frequency);
      lfo.start();

      // Soft pink-ish space noise bed.
      const noiseBuffer = this.createPinkNoiseBuffer(ctx, 2);
      this.noiseBuffer = noiseBuffer;
      const noise = ctx.createBufferSource();
      noise.buffer = noiseBuffer;
      noise.loop = true;
      const noiseFilter = ctx.createBiquadFilter();
      noiseFilter.type = 'bandpass';
      noiseFilter.frequency.value = 320;
      noiseFilter.Q.value = 0.5;
      const noiseGain = ctx.createGain();
      noiseGain.gain.value = 0.035;
      noise.connect(noiseFilter).connect(noiseGain).connect(master);
      noise.start();
      this.noiseSource = noise;

      this.started = true;
      this.applyMasterGain();
      if (ctx.state === 'suspended') {
        void ctx.resume().catch(() => undefined);
      }
    } catch {
      this.started = false;
    }
  }

  trigger(kind: SoundCueKind, strength = 1): void {
    if (!this.started || !this.ctx || !this.master || this.muted || this.disposed) return;
    try {
      const ctx = this.ctx;
      const now = ctx.currentTime;
      const level = Math.max(0.15, Math.min(1, strength));
      switch (kind) {
        case 'ui':
          this.blip(ctx, now, 'triangle', 620, 210, 0.045, 0.11 * level);
          this.blip(ctx, now, 'square', 140, 70, 0.03, 0.05 * level);
          break;
        case 'wave':
          this.blip(ctx, now, 'sine', 1080, 420, 0.42, 0.19 * level);
          this.blip(ctx, now + 0.01, 'sine', 540, 210, 0.55, 0.07 * level);
          break;
        case 'echo':
          // Заметный двойной сонарный отклик поверх дрона.
          this.blip(ctx, now, 'sine', 1320, 980, 0.24, 0.3 * level);
          this.blip(ctx, now + 0.14, 'sine', 1000, 720, 0.36, 0.24 * level);
          this.blip(ctx, now, 'triangle', 190, 120, 0.46, 0.2 * level);
          this.blip(ctx, now, 'triangle', 287, 173, 0.32, 0.11 * level);
          this.noiseBurst(ctx, now, 0.18, 520, 0.12 * level, 'bandpass', 2.2);
          break;
        case 'comms':
          this.noiseBurst(ctx, now, 0.26, 1700, 0.13 * level, 'bandpass', 1.1);
          this.blip(ctx, now + 0.03, 'square', 95, 82, 0.12, 0.07 * level);
          this.noiseBurst(ctx, now + 0.12, 0.12, 950, 0.06 * level, 'highpass', 0.7);
          break;
        case 'alert':
          this.blip(ctx, now, 'sawtooth', 78, 52, 0.45, 0.13 * level);
          this.noiseBurst(ctx, now, 0.2, 240, 0.1 * level, 'lowpass', 0.6);
          this.noiseBurst(ctx, now + 0.28, 0.18, 210, 0.08 * level, 'lowpass', 0.6);
          break;
        case 'danger':
          this.noiseBurst(ctx, now, 0.14, 200, 0.11 * level, 'lowpass', 0.8);
          this.blip(ctx, now, 'sawtooth', 58, 54, 0.16, 0.07 * level);
          break;
        default:
          break;
      }
    } catch {
      // Audio errors must never break UI.
    }
  }

  dispose(): void {
    this.disposed = true;
    this.started = false;
    try {
      this.noiseSource?.stop();
    } catch { /* ignore */ }
    try {
      void this.ctx?.close();
    } catch { /* ignore */ }
    this.ctx = null;
    this.master = null;
    this.droneGain = null;
    this.noiseSource = null;
    this.noiseBuffer = null;
  }

  private blip(
    ctx: AudioContext,
    at: number,
    type: OscillatorType,
    fromHz: number,
    toHz: number,
    duration: number,
    peak: number,
  ): void {
    if (!this.master) return;
    const osc = ctx.createOscillator();
    osc.type = type;
    osc.frequency.setValueAtTime(fromHz, at);
    osc.frequency.exponentialRampToValueAtTime(Math.max(20, toHz), at + duration);
    const gain = ctx.createGain();
    gain.gain.setValueAtTime(0.0001, at);
    gain.gain.exponentialRampToValueAtTime(Math.max(0.0002, peak), at + 0.012);
    gain.gain.exponentialRampToValueAtTime(0.0001, at + duration);
    osc.connect(gain).connect(this.master);
    osc.start(at);
    osc.stop(at + duration + 0.03);
  }

  private noiseBurst(
    ctx: AudioContext,
    at: number,
    duration: number,
    frequency: number,
    peak: number,
    filterType: BiquadFilterType,
    q: number,
  ): void {
    if (!this.master || !this.noiseBuffer) return;
    const source = ctx.createBufferSource();
    source.buffer = this.noiseBuffer;
    const filter = ctx.createBiquadFilter();
    filter.type = filterType;
    filter.frequency.value = frequency;
    filter.Q.value = q;
    const gain = ctx.createGain();
    gain.gain.setValueAtTime(0.0001, at);
    gain.gain.exponentialRampToValueAtTime(Math.max(0.0002, peak), at + 0.01);
    gain.gain.exponentialRampToValueAtTime(0.0001, at + duration);
    source.connect(filter).connect(gain).connect(this.master);
    source.start(at, Math.random() * 1.2, duration + 0.03);
  }

  private createPinkNoiseBuffer(ctx: AudioContext, seconds: number): AudioBuffer {
    const length = Math.max(1, Math.floor(ctx.sampleRate * seconds));
    const buffer = ctx.createBuffer(1, length, ctx.sampleRate);
    const data = buffer.getChannelData(0);
    let b0 = 0; let b1 = 0; let b2 = 0; let b3 = 0; let b4 = 0; let b5 = 0; let b6 = 0;
    for (let i = 0; i < length; i++) {
      const white = Math.random() * 2 - 1;
      b0 = 0.99886 * b0 + white * 0.0555179;
      b1 = 0.99332 * b1 + white * 0.0750759;
      b2 = 0.96900 * b2 + white * 0.1538520;
      b3 = 0.86650 * b3 + white * 0.3104856;
      b4 = 0.55000 * b4 + white * 0.5329522;
      b5 = -0.7616 * b5 - white * 0.0168980;
      data[i] = (b0 + b1 + b2 + b3 + b4 + b5 + b6 + white * 0.5362) * 0.11;
      b6 = white * 0.115926;
    }
    return buffer;
  }
}
