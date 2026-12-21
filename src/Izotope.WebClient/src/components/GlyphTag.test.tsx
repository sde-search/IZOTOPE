import { act } from 'react';
import { createRoot } from 'react-dom/client';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';
import { GlyphTag } from './GlyphTag';
import { shortGlyph } from '../utils/glyphFormat';

const FULL = '⟨✸◈3Σ 1Ψ7Ω Ξ7Π✶ 519※ ΦΠ✦8 ✦7◇Ψ ◇4Ψ4 А✸6⌬ ◇ЖΩ✧ ◆2ЖΨ ✸ΩΦ9 9Ω0◇ ББ◈0 ◈Ω✶Π ◇7ΦБ ✸◈✶✧ 95◈✦ ◆◆4⟩';

let root: ReturnType<typeof createRoot> | null = null;
let container: HTMLDivElement | null = null;
const originalExecCommand = document.execCommand;

beforeEach(() => {
  (globalThis as unknown as { IS_REACT_ACT_ENVIRONMENT: boolean }).IS_REACT_ACT_ENVIRONMENT = true;
  container = document.createElement('div');
  document.body.appendChild(container);
  root = createRoot(container);
});

afterEach(async () => {
  if (root) await act(async () => root!.unmount());
  root = null;
  container?.remove();
  container = null;
  document.execCommand = originalExecCommand;
  document.querySelectorAll('.glyph-menu').forEach((node) => node.remove());
});

describe('GlyphTag', () => {
  it('left click opens menu with full glyph and copies full glyph, not short alias', async () => {
    let copiedValue = '';
    document.execCommand = vi.fn(() => {
      copiedValue = (document.querySelector('textarea') as HTMLTextAreaElement | null)?.value ?? '';
      return true;
    }) as unknown as typeof document.execCommand;
    const parentClick = vi.fn();

    await act(async () => {
      root!.render(
        <div onClick={parentClick}>
          <GlyphTag glyph={FULL} />
        </div>,
      );
    });
    const tag = container!.querySelector<HTMLElement>('.glyph-tag')!;
    expect(tag.textContent).toBe(shortGlyph(FULL));
    expect(tag.title).toBe(FULL);

    await act(async () => { tag.click(); });
    expect(tag.textContent).not.toBe(FULL);
    expect(tag.textContent).toBe(shortGlyph(FULL));
    const menu = document.body.querySelector('.glyph-menu');
    expect(menu).not.toBeNull();
    expect(menu!.textContent).toContain(FULL);
    const copyButton = Array.from(menu!.querySelectorAll('button'))
      .find((button) => button.textContent?.includes('КОПИРОВАТЬ'));
    expect(copyButton).toBeTruthy();

    await act(async () => { copyButton!.click(); await Promise.resolve(); });
    expect(document.execCommand).toHaveBeenCalledWith('copy');
    expect(copiedValue).toBe(FULL);
    await act(async () => { await Promise.resolve(); });
    expect(copyButton!.textContent).toContain('СКОПИРОВАНО');
  });

  it('stops click propagation so the parent button is not triggered', async () => {
    const parentClick = vi.fn();
    await act(async () => {
      root!.render(
        <button onClick={parentClick}><GlyphTag glyph={FULL} /></button>,
      );
    });
    const tag = container!.querySelector<HTMLElement>('.glyph-tag')!;
    await act(async () => { tag.click(); });
    expect(parentClick).not.toHaveBeenCalled();
  });

  it('offers contextual action buttons when callbacks are provided', async () => {
    const onInsertDraft = vi.fn();
    const onSetCourse = vi.fn();
    await act(async () => {
      root!.render(<GlyphTag glyph={FULL} onInsertDraft={onInsertDraft} onSetCourse={onSetCourse} />);
    });
    await act(async () => { container!.querySelector<HTMLElement>('.glyph-tag')!.click(); });
    const buttons = Array.from(document.body.querySelectorAll<HTMLButtonElement>('.glyph-menu button'));
    const insert = buttons.find((button) => button.textContent === 'В КУРС')!;
    await act(async () => { insert.click(); });
    expect(onInsertDraft).toHaveBeenCalledWith(FULL);
  });
});
