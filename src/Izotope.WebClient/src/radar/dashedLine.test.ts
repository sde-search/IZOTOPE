import type { Graphics } from 'pixi.js';
import { describe, expect, it, vi } from 'vitest';
import { buildDashSegments, drawDashedLine } from './dashedLine';

describe('dashedLine', () => {
  it('builds deterministic dash segments and skips zero-length/NaN lines', () => {
    const segments = buildDashSegments(0, 0, 20, 0, 5, 5);
    expect(segments).toEqual([
      { x1: 0, y1: 0, x2: 5, y2: 0 },
      { x1: 10, y1: 0, x2: 15, y2: 0 },
    ]);
    expect(buildDashSegments(10, 10, 10, 10)).toEqual([]);
    expect(buildDashSegments(0, 0, Number.NaN, 5)).toEqual([]);
    expect(buildDashSegments(0, 0, 0, -20, 4, 4)).toHaveLength(3);
  });

  it('caps the number of dashes with maxDashes', () => {
    const segments = buildDashSegments(0, 0, 1000, 0, 2, 2, 3);
    expect(segments).toHaveLength(3);
    expect(buildDashSegments(0, 0, 1000, 0, 2, 2, 0)).toEqual([]);
  });

  it('draws all dashes with one stroke and keeps width/alpha in style', () => {
    const chain = {
      moveTo: vi.fn(),
      lineTo: vi.fn(),
      stroke: vi.fn(),
    };
    chain.moveTo.mockReturnValue(chain);
    chain.lineTo.mockReturnValue(chain);
    chain.stroke.mockReturnValue(chain);
    drawDashedLine(chain as unknown as Graphics, 0, 0, 20, 0, {
      color: 0xd89a3c, alpha: 0.7, width: 1, dashPx: 5, gapPx: 5,
    });
    expect(chain.moveTo).toHaveBeenCalledTimes(2);
    expect(chain.lineTo).toHaveBeenCalledTimes(2);
    expect(chain.stroke).toHaveBeenCalledTimes(1);
    expect(chain.stroke).toHaveBeenCalledWith({ width: 1, color: 0xd89a3c, alpha: 0.7 });
  });

  it('does not call stroke for empty geometry', () => {
    const chain = {
      moveTo: vi.fn().mockReturnThis(),
      lineTo: vi.fn().mockReturnThis(),
      stroke: vi.fn().mockReturnThis(),
    };
    drawDashedLine(chain as unknown as Graphics, 5, 5, 5, 5, { color: 0xffffff });
    expect(chain.stroke).not.toHaveBeenCalled();
  });
});
