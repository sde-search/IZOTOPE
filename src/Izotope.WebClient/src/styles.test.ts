import { readFileSync } from 'node:fs';
import path from 'node:path';
import { fileURLToPath } from 'node:url';
import { describe, expect, it } from 'vitest';

const css = readFileSync(path.join(path.dirname(fileURLToPath(import.meta.url)), 'styles.css'), 'utf8');

function ruleBody(selector: string): string {
  const escaped = selector.replace(/[.*+?^${}()|[\]\\]/g, '\\$&');
  const match = new RegExp(`(?:^|\\n)${escaped}\\s*\\{([^}]*)\\}`).exec(css);
  expect(match, `CSS rule ${selector} not found`).not.toBeNull();
  return match![1];
}

function atRuleBody(header: string): string {
  const start = css.indexOf(header);
  expect(start, `at-rule ${header} not found`).toBeGreaterThanOrEqual(0);
  const open = css.indexOf('{', start);
  let depth = 0;
  for (let i = open; i < css.length; i += 1) {
    if (css[i] === '{') depth += 1;
    else if (css[i] === '}') {
      depth -= 1;
      if (depth === 0) return css.slice(open + 1, i);
    }
  }
  return '';
}

describe('styles.css rhythm tokens and window fill', () => {
  it('defines central typography and spacing tokens in :root', () => {
    const root = ruleBody(':root');
    for (const token of [
      '--font-scale: 1.2;',
      '--lh-body: 1.5;',
      '--lh-tight: 1.32;',
      '--gap-xs: 6px;',
      '--gap-sm: 10px;',
      '--gap-md: 14px;',
      '--pad-row: 7px 10px;',
      '--pad-panel: 14px 16px;',
    ]) {
      expect(root).toContain(token);
    }
  });

  it('uses only rhythm line-height tokens in CSS', () => {
    const values = Array.from(css.matchAll(/line-height:\s*([^;]+);/g)).map((m) => m[1].trim());
    expect(values.length).toBeGreaterThan(20);
    for (const value of values) {
      expect(['var(--lh-body)', 'var(--lh-tight)'], `unexpected line-height: ${value}`).toContain(value);
    }
  });

  it('keeps delta-flash inline (no absolute overlay) and uses flow line placement', () => {
    const delta = ruleBody('.delta-flash');
    expect(delta).not.toMatch(/position\s*:/);
    expect(delta).not.toMatch(/top\s*:/);
    expect(delta).not.toMatch(/right\s*:/);
    expect(delta).not.toMatch(/z-index\s*:/);
    expect(delta).toContain('display: inline-flex');
    const amountGroup = ruleBody('.cargo-amount-group');
    expect(amountGroup).toContain('display: inline-flex');
    const line = ruleBody('.cargo-line');
    expect(line).toContain('padding: 7px 2px');
    expect(line).toContain('line-height: var(--lh-body)');
  });

  it('makes floating window body and scale root flex-fill', () => {
    const body = ruleBody('.floating-window-body');
    expect(body).toContain('display: flex');
    expect(body).toContain('flex-direction: column');
    expect(body).toContain('min-height: 0');
    expect(body).toContain('height: 100%');
    expect(body).toContain('flex: 1 1 auto');
    expect(body).toContain('overflow: auto');
    const scaleRoot = ruleBody('.window-scale-root');
    expect(scaleRoot).toContain('display: flex');
    expect(scaleRoot).toContain('flex-direction: column');
    expect(scaleRoot).toContain('flex: 1 1 auto');
    expect(scaleRoot).toContain('min-height: 100%');
    expect(scaleRoot).toContain('width: 100%');
  });

  it('adds responsive fill and container-query column rules for windows', () => {
    expect(css).toContain('@container window (min-width: 730px)');
    expect(css).toContain('@container window (min-width: 860px)');
    expect(css).toContain('@container window (min-width: 1240px)');
    expect(ruleBody('.cargo-groups')).toContain('grid-template-columns: repeat(auto-fit, minmax(min(260px, 100%), 1fr))');
    expect(ruleBody('.ship-processes-section')).toContain('grid-template-columns: repeat(auto-fit, minmax(210px, 1fr))');
    expect(ruleBody('.cargo-window-grid')).toContain('align-items: stretch');
    expect(ruleBody('.scan-results')).toContain('flex: 1 1 auto');
    expect(ruleBody('.scan-results-list')).toContain('overflow-y: auto');
    expect(ruleBody('.ether-window-grid .log-stream.compact')).toContain('overflow-y: auto');
  });

  it('resets grid rows and fixed heights for stacked scanner/cargo windows at <=540px', () => {
    const block = atRuleBody('@container window (max-width: 540px)');
    expect(block.replace(/\s+/g, ' ')).toContain('grid-template-columns: minmax(0, 1fr); grid-template-rows: auto minmax(0, 1fr);');
    expect(block).toContain('.cargo-window-grid > .splitter-panel.compact { height: auto; flex: 0 0 auto; }');
    expect(block).toContain('.scanner-window-grid > .antenna-panel { height: auto; }');
    expect(block).toMatch(/\.splitter-panel\.compact \.pump-controls \{[^}]*overflow-y: visible;/);
    expect(block).toContain('.ship-processes-section { grid-template-columns: minmax(0, 1fr); }');
  });

  it('does not override collapsed event console height in floating window', () => {
    expect(css).not.toContain('.floating-window-body .event-console {');
    expect(ruleBody('.floating-window-body .event-console:not(.collapsed)')).toContain('max-height: none');
  });

  it('styles desktop grid, antenna modes, map window and hover card', () => {
    expect(css).toContain('.bridge-app::before');
    expect(css).toContain('background-size: 20px 20px;');
    expect(css).toContain(".bridge-app[data-window-dragging='true']::before");
    for (const mode of ['silence', 'receive', 'radar-passive', 'transmit', 'radar-active']) {
      expect(css).toContain(`.floating-window[data-window-id='antenna'][data-antenna-mode='${mode}']`);
    }
    expect(css).toContain(".floating-window[data-window-id='antenna'][data-antenna-rebuilding='true']");
    expect(css).toContain('.floating-window[data-window-id=\'map\'] .floating-window-body');
    expect(css).toContain('.target-card-layer');
    expect(css).toContain('.ship-identity-icon');
    expect(css).toContain('.radar-hover-card');
    expect(css).toContain('.broadcast-panel');
  });
});
