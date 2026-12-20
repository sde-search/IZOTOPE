import { describe, expect, it } from 'vitest';
import { SoundEngine } from './SoundEngine';

describe('SoundEngine', () => {
  it('is safe without Web Audio and supports controls before start', () => {
    const engine = new SoundEngine();
    expect(engine.isStarted).toBe(false);
    expect(() => {
      engine.setVolume(0.5);
      engine.setMuted(true);
      engine.trigger('ui');
      engine.trigger('wave');
      engine.trigger('echo');
      engine.trigger('comms');
      engine.trigger('alert');
      engine.trigger('danger');
      engine.start();
      engine.dispose();
    }).not.toThrow();
  });
});
