import { useEffect, useRef } from 'react';
import type { AudioCue } from '../store';

interface Props {
  cue: AudioCue | null;
}

/** Mini oscilloscope: baseline noise + decaying bursts triggered by radar/comms events. */
export function Oscilloscope({ cue }: Props) {
  const canvasRef = useRef<HTMLCanvasElement | null>(null);
  const burstRef = useRef({ strength: 0, phase: 0 });

  useEffect(() => {
    if (!cue) return;
    burstRef.current.strength = Math.min(1, Math.max(0.35, cue.strength ?? 0.7));
    burstRef.current.phase += 0.9;
  }, [cue]);

  useEffect(() => {
    const canvas = canvasRef.current;
    if (!canvas) return;
    const ctx = canvas.getContext('2d');
    if (!ctx) return;
    let raf = 0;
    let t = 0;

    const draw = () => {
      const dpr = Math.min(2, window.devicePixelRatio || 1);
      const width = canvas.clientWidth;
      const height = canvas.clientHeight;
      if (canvas.width !== Math.round(width * dpr) || canvas.height !== Math.round(height * dpr)) {
        canvas.width = Math.round(width * dpr);
        canvas.height = Math.round(height * dpr);
      }
      ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
      ctx.clearRect(0, 0, width, height);
      ctx.fillStyle = '#07090c';
      ctx.fillRect(0, 0, width, height);

      // grid
      ctx.strokeStyle = 'rgba(34, 44, 54, 0.8)';
      ctx.lineWidth = 1;
      for (let x = 0; x <= width; x += width / 8) {
        ctx.beginPath();
        ctx.moveTo(x, 0);
        ctx.lineTo(x, height);
        ctx.stroke();
      }
      for (let y = 0; y <= height; y += height / 4) {
        ctx.beginPath();
        ctx.moveTo(0, y);
        ctx.lineTo(width, y);
        ctx.stroke();
      }
      ctx.strokeStyle = 'rgba(79, 168, 160, 0.25)';
      ctx.beginPath();
      ctx.moveTo(0, height / 2);
      ctx.lineTo(width, height / 2);
      ctx.stroke();

      const burst = burstRef.current;
      burst.strength *= 0.985;
      t += 0.025;
      const amp = height * 0.18 + burst.strength * height * 0.3;
      ctx.shadowColor = 'rgba(79, 168, 160, 0.65)';
      ctx.shadowBlur = 6;
      ctx.strokeStyle = burst.strength > 0.12 ? '#d89a3c' : '#4fa8a0';
      ctx.lineWidth = 1.4;
      ctx.beginPath();
      for (let x = 0; x <= width; x += 2) {
        const p = x / Math.max(1, width);
        const wave = Math.sin(p * 26 + t * 2 + burst.phase) * 0.45
          + Math.sin(p * 67 - t * 1.3) * 0.2 * (0.4 + burst.strength)
          + Math.sin(p * 7 + t) * 0.15;
        const spike = burst.strength * Math.exp(-Math.pow((p - 0.5) * 7, 2)) * Math.sin(p * 140 + t * 6);
        const y = height / 2 + (wave + spike) * amp;
        if (x === 0) ctx.moveTo(x, y);
        else ctx.lineTo(x, y);
      }
      ctx.stroke();
      ctx.shadowBlur = 0;
      raf = requestAnimationFrame(draw);
    };
    raf = requestAnimationFrame(draw);
    return () => cancelAnimationFrame(raf);
  }, []);

  return (
    <div className="scope-box">
      <div className="scope-head">
        <span>ОСЦИЛЛОГРАФ ЭФИРА</span>
        <span className="scope-led" />
      </div>
      <canvas ref={canvasRef} className="scope-canvas" />
    </div>
  );
}
