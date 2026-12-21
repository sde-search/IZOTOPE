const SHORT_ALPHABET = 'ABCDEFGHJKLMNPQRSTUVWXYZ23456789';

/**
 * Детерминированный короткий алиас полного глифа.
 * Полный глиф остаётся единственным источником истины для API/сравнений/полей ввода.
 */
export function shortGlyph(fullGlyph: string): string {
  const input = fullGlyph ?? '';
  let hash = 0x811c9dc5;
  for (let i = 0; i < input.length; i++) {
    hash ^= input.charCodeAt(i);
    hash = Math.imul(hash, 0x01000193) >>> 0;
  }
  let value = (hash ^ (input.length * 0x9e3779b1)) >>> 0;
  let code = '';
  for (let i = 0; i < 6; i++) {
    code += SHORT_ALPHABET[value & 31];
    value = (value >>> 5) ^ (i + 1);
  }
  return `G-${code}`;
}
