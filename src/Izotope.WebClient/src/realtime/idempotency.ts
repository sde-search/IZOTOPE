/**
 * LAN HTTP fallback: crypto.randomUUID is only available in secure contexts.
 * Generate RFC-4122-ish keys with getRandomValues and a final Math.random fallback.
 */
export interface CryptoLike {
  randomUUID?: () => string;
  getRandomValues?: <T extends ArrayBufferView>(array: T) => T;
}

let sequence = 0;

export function generateIdempotencyKey(
  cryptoLike: CryptoLike | undefined = typeof globalThis !== 'undefined'
    ? (globalThis.crypto as unknown as CryptoLike)
    : undefined,
  now: number = Date.now(),
): string {
  if (cryptoLike?.randomUUID) {
    try {
      const value = cryptoLike.randomUUID();
      if (typeof value === 'string' && value.length >= 8) return value;
    } catch {
      // continue to getRandomValues
    }
  }

  if (cryptoLike?.getRandomValues) {
    try {
      const bytes = new Uint8Array(16);
      cryptoLike.getRandomValues(bytes);
      // UUID v4
      bytes[6] = (bytes[6] & 0x0f) | 0x40;
      bytes[8] = (bytes[8] & 0x3f) | 0x80;
      const hex = Array.from(bytes, (b) => b.toString(16).padStart(2, '0')).join('');
      return `${hex.slice(0, 8)}-${hex.slice(8, 12)}-${hex.slice(12, 16)}-${hex.slice(16, 20)}-${hex.slice(20)}`;
    } catch {
      // continue to Math.random
    }
  }

  sequence = (sequence + 1) % 1_000_000;
  const rand = () => Math.floor(Math.random() * 0xffffffff).toString(16).padStart(8, '0');
  return `k-${now.toString(36)}-${sequence.toString(36)}-${rand()}-${rand()}`;
}
