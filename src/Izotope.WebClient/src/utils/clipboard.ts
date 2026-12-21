/** Копирование текста в буфер: Clipboard API на HTTPS + execCommand-фолбэк на HTTP. */
export async function copyTextToClipboard(text: string): Promise<boolean> {
  if (typeof window !== 'undefined'
    && window.isSecureContext
    && typeof navigator !== 'undefined'
    && navigator.clipboard?.writeText) {
    try {
      await navigator.clipboard.writeText(text);
      return true;
    } catch {
      // fall through to the legacy fallback
    }
  }
  return fallbackCopy(text);
}

function fallbackCopy(text: string): boolean {
  if (typeof document === 'undefined') return false;
  let textarea: HTMLTextAreaElement | null = null;
  try {
    textarea = document.createElement('textarea');
    textarea.value = text;
    textarea.setAttribute('readonly', '');
    textarea.style.position = 'fixed';
    textarea.style.left = '-9999px';
    textarea.style.top = '0';
    textarea.style.opacity = '0';
    document.body.appendChild(textarea);
    textarea.focus();
    textarea.select();
    textarea.setSelectionRange(0, text.length);
    const ok = typeof document.execCommand === 'function' && document.execCommand('copy');
    return Boolean(ok);
  } catch {
    return false;
  } finally {
    textarea?.remove();
  }
}
