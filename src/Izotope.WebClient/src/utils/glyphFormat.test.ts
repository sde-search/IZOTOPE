import { describe, expect, it } from 'vitest';
import { shortGlyph } from './glyphFormat';

const A = '⟨✸◈3Σ 1Ψ7Ω Ξ7Π✶ 519※ ΦΠ✦8 ✦7◇Ψ ◇4Ψ4 А✸6⌬ ◇ЖΩ✧ ◆2ЖΨ ✸ΩΦ9 9Ω0◇ ББ◈0 ◈Ω✶Π ◇7ΦБ ✸◈✶✧ 95◈✦ ◆◆4⟩';
const B = '⟨007⟁ 77◆9 ЖЖΦ⬢ 6Σ◇Π ✧✧◆Φ ⬢2⬡⬢ ✸7Λ⬢ 42ΦΦ 7⬡◆Λ Ω✶80 ◈ΠΞΩ ⬢1✦✸ ◆✶92 ✶3◈✧ ※Ж6Б ✸АΣЖ ΩА✧Ψ ⟁3Ξ⟩';

describe('shortGlyph', () => {
  it('is deterministic and matches G-XXXXXX readable alphabet', () => {
    expect(shortGlyph(A)).toBe(shortGlyph(A));
    expect(shortGlyph(A)).toMatch(/^G-[ABCDEFGHJKLMNPQRSTUVWXYZ23456789]{6}$/);
    expect(shortGlyph(A)).not.toContain('0');
    expect(shortGlyph(A)).not.toContain('O');
    expect(shortGlyph(A)).not.toContain('1');
    expect(shortGlyph(A)).not.toContain('I');
  });

  it('maps different sectors to different aliases', () => {
    expect(shortGlyph(A)).not.toBe(shortGlyph(B));
  });
});
