import { describe, expect, it } from 'vitest';
import { generateIdempotencyKey } from './idempotency';

describe('generateIdempotencyKey', () => {
  it('uses randomUUID when available', () => {
    expect(generateIdempotencyKey({ randomUUID: () => 'uuid-1234' })).toBe('uuid-1234');
  });

  it('falls back to getRandomValues on LAN HTTP (no randomUUID)', () => {
    const fakeCrypto = {
      getRandomValues: <T extends ArrayBufferView>(array: T) => {
        const bytes = new Uint8Array(array.buffer, array.byteOffset, array.byteLength);
        bytes.forEach((_, index) => { bytes[index] = index; });
        return array;
      },
    };
    const key = generateIdempotencyKey(fakeCrypto, 0);
    expect(key).toMatch(/^[0-9a-f]{8}-[0-9a-f]{4}-4[0-9a-f]{3}-[89ab][0-9a-f]{3}-[0-9a-f]{12}$/);
    expect(generateIdempotencyKey(fakeCrypto, 0)).toBe(key);
  });

  it('falls back to time+random when crypto is unavailable', () => {
    const key = generateIdempotencyKey({}, 123456);
    expect(key).toContain('k-');
    expect(generateIdempotencyKey({}, 123456)).not.toBe(key);
  });
});
