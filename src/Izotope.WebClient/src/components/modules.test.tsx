import { renderToStaticMarkup } from 'react-dom/server';
import { describe, expect, it } from 'vitest';
import { MODULE_DEFS } from '../windows/WindowManager';
import { TopBar } from './TopBar';

describe('TopBar module strip', () => {
  it('renders all module buttons, no game name and pilot portrait', () => {
    const html = renderToStaticMarkup(<TopBar />);
    expect(html).not.toContain('IZOTOPE');
    expect(html).not.toContain('TACTICAL BRIDGE');
    expect(html).toContain('topbar-modules');
    expect((html.match(/class="module-btn/g) ?? []).length).toBe(MODULE_DEFS.length);
    for (const def of MODULE_DEFS) expect(html).toContain(def.title);
    expect(html).toContain('window-tile-btn');
    expect(html).toContain('window-reset-btn');
    expect(html).toContain('СООБЩ.');
    expect(html).toContain('pilot-portrait');
    expect(html).toContain('/api/player/');
  });
});
