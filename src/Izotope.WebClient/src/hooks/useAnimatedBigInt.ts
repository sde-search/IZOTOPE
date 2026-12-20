import { useEffect, useRef, useState } from 'react';
import { interpolateBigInt, parseBigInt, type BigIntLike } from '../realtime/bigint';

/** Smoothly animates a BigInt value over durationMs using requestAnimationFrame. */
export function useAnimatedBigInt(value: BigIntLike, durationMs = 650): bigint {
  const target = parseBigInt(value);
  const [display, setDisplay] = useState<bigint>(target);
  const displayRef = useRef<bigint>(target);
  const fromRef = useRef<bigint>(target);
  const targetRef = useRef<bigint>(target);

  useEffect(() => {
    if (targetRef.current === target) return;
    fromRef.current = displayRef.current;
    targetRef.current = target;
    let raf = 0;
    const started = performance.now();
    const step = (now: number) => {
      const t = Math.min(1, (now - started) / Math.max(1, durationMs));
      const next = interpolateBigInt(fromRef.current, target, t);
      displayRef.current = next;
      setDisplay(next);
      if (t < 1) raf = requestAnimationFrame(step);
    };
    raf = requestAnimationFrame(step);
    return () => cancelAnimationFrame(raf);
  }, [target, durationMs]);

  return display;
}
