import { describe, expect, it } from 'vitest';
import { entityIconUrl, playerPortraitUrl, substanceIconUrl } from './icons';

describe('icon urls', () => {
  it('builds stable server icon/portrait endpoints', () => {
    expect(entityIconUrl('33720')).toBe('/api/icon/33720');
    expect(entityIconUrl(34062)).toBe('/api/icon/34062');
    expect(substanceIconUrl(101)).toBe('/api/icons/substance/101');
    expect(substanceIconUrl('216')).toBe('/api/icons/substance/216');
    expect(playerPortraitUrl('1001')).toBe('/api/player/1001/portrait');
    expect(playerPortraitUrl(null)).toBe('/api/player/portrait');
  });
});
