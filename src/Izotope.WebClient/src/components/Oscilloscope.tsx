import { useEffect, useRef } from 'react';
import type { AudioCue } from '../store';

interface Props {
  cue: AudioCue | null;
}

/** Мини-индикатор активности эфира ~110×24px: шумовая линия + затухающие всплески. */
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
      const width = Math.max(40, canvas.clientWidth || 110);
      const height = Math.max(16, canvas.clientHeight || 24);
      if (canvas.width !== Math.round(width * dpr) || canvas.height !== Math.round(height * dpr)) {
        canvas.width = Math.round(width * dpr);
        canvas.height = Math.round(height * dpr);
      }
      ctx.setTransform(dpr, 0, 0, dpr, 0, 0);
      ctx.clearRect(0, 0, width, height);
      ctx.fillStyle = '#07090c';
      ctx.fillRect(0, 0, width, height);

      const burst = burstRef.current;
      burst.strength *= 0.985;
      t += 0.04;
      const amp = height * 0.18 + burst.strength * height * 0.28;
      ctx.strokeStyle = burst.strength > 0.12 ? '#d89a3c' : '#4fa8a0';
      ctx.lineWidth = 1.1;
      ctx.shadowColor = 'rgba(79, 168, 160, 0.55)';
      ctx.shadowBlur = 4;
      ctx.beginPath();
      for (let x = 0; x <= width; x += 2) {
        const p = x / Math.max(1, width);
        const wave = Math.sin(p * 22 + t * 2 + burst.phase) * 0.45
          + Math.sin(p * 61 - t * 1.4) * 0.22 * (0.4 + burst.strength);
        const spike = burst.strength * Math.exp(-Math.pow((p - 0.5) * 6, 2)) * Math.sin(p * 120 + t * 6);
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
    <canvas
      ref={canvasRef}
      className="osc-inline"
      aria-label="Индикатор активности эфира"
      title="Активность эфира"
    />
  );
}
