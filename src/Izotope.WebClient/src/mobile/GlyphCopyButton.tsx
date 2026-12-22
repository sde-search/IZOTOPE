import { useEffect, useRef, useState } from 'react';
import { copyTextToClipboard } from '../utils/clipboard';

interface GlyphCopyButtonProps {
  glyph: string;
  label?: string;
  className?: string;
}

export function GlyphCopyButton({ glyph, label = 'КОПИРОВАТЬ', className = '' }: GlyphCopyButtonProps) {
  const [status, setStatus] = useState<'idle' | 'copied' | 'failed'>('idle');
  const timerRef = useRef<number | null>(null);

  useEffect(() => () => {
    if (timerRef.current !== null) window.clearTimeout(timerRef.current);
  }, []);

  const handleCopy = async () => {
    const ok = await copyTextToClipboard(glyph);
    setStatus(ok ? 'copied' : 'failed');
    if (timerRef.current !== null) window.clearTimeout(timerRef.current);
    timerRef.current = window.setTimeout(() => setStatus('idle'), 1500);
  };

  const text = status === 'copied' ? 'СКОПИРОВАНО' : status === 'failed' ? 'ОШИБКА' : label;
  return (
    <button
      type="button"
      className={`mob-btn mob-copy-btn ${className}`.trim()}
      onClick={() => void handleCopy()}
      aria-label="Копировать глиф"
    >
      {text}
    </button>
  );
}
