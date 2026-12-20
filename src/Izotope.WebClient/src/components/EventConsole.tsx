import { useMemo, useState } from 'react';
import { useAppStore, type LogLine } from '../store';
import { Oscilloscope } from './Oscilloscope';

function renderWithGlyphs(message: string, onGlyph: (glyph: string) => void) {
  const parts: React.ReactNode[] = [];
  const regex = /⟨[^⟩]+⟩/g;
  let last = 0;
  let match: RegExpExecArray | null;
  while ((match = regex.exec(message)) !== null) {
    if (match.index > last) parts.push(message.slice(last, match.index));
    const glyph = match[0];
    parts.push(
      <button
        key={`${glyph}-${match.index}`}
        className="glyph-link"
        title="Подсветить пеленг на радаре и подставить в курс"
        onClick={() => onGlyph(glyph)}
      >{glyph}</button>,
    );
    last = match.index + glyph.length;
  }
  if (last < message.length) parts.push(message.slice(last));
  return parts;
}

function kindClass(kind: string): string {
  if (kind.includes('alert') || kind === 'error') return 'danger';
  if (kind.includes('wave') || kind.includes('scan')) return 'sonar';
  if (kind.includes('echo') || kind.includes('comms') || kind === 'chat_in' || kind === 'chat_message') return 'violet';
  if (kind.includes('course') || kind.includes('nav')) return 'amber';
  return '';
}

/** Компактный сворачиваемый журнал эфира с мини-осциллографом в заголовке. */
export function EventConsole() {
  const events = useAppStore((s) => s.events);
  const liveLines = useAppStore((s) => s.liveLines);
  const audioCue = useAppStore((s) => s.audioCue);
  const glyphDraft = useAppStore((s) => s.glyphDraft);
  const setGlyphDraft = useAppStore((s) => s.setGlyphDraft);
  const setHighlightGlyph = useAppStore((s) => s.setHighlightGlyph);
  const setCourse = useAppStore((s) => s.setCourse);
  const pending = useAppStore((s) => s.pending);
  const entityId = useAppStore((s) => s.selectedEntityId);
  const [expanded, setExpanded] = useState(true);

  const lines = useMemo<LogLine[]>(() => {
    const merged = [...liveLines, ...events];
    return merged.slice(0, 120);
  }, [events, liveLines]);

  const onGlyph = (glyph: string) => {
    setHighlightGlyph(glyph);
    setGlyphDraft(glyph);
  };

  const busy = pending.some((item) => item.label === 'Курс по глифу');

  return (
    <section className={`dock-panel event-console ${expanded ? 'expanded' : 'collapsed'}`}>
      <div className="event-console-head">
        <span className="panel-index">06</span>
        <button
          className="icon-btn"
          title={expanded ? 'Свернуть журнал эфира' : 'Развернуть журнал эфира'}
          onClick={() => setExpanded((value) => !value)}
        >{expanded ? '▾' : '▸'}</button>
        <span className="event-title">ЭФИР</span>
        <span className="panel-count">{lines.length}</span>
        <Oscilloscope cue={audioCue} />
      </div>
      {expanded && (
        <>
          <form
            className="course-by-glyph compact"
            onSubmit={(event) => {
              event.preventDefault();
              if (glyphDraft.trim() && entityId) void setCourse(glyphDraft.trim());
            }}
          >
            <input
              className="text-input mono small"
              placeholder="Глиф ⟨…⟩"
              value={glyphDraft}
              onChange={(event) => setGlyphDraft(event.target.value)}
            />
            <button className="btn small" disabled={busy || !glyphDraft.trim() || !entityId}>
              {busy ? '…' : 'КУРС'}
            </button>
          </form>
          <div className="log-stream compact">
            {lines.length === 0 && <div className="hint">Журнал пуст.</div>}
            {lines.map((line) => (
              <div key={line.id} className={`log-line ${kindClass(line.kind)}`}>
                <span className="log-time mono">{line.createdAt ? new Date(line.createdAt).toISOString().slice(11, 19) : '—'}</span>
                <span className={`log-kind ${kindClass(line.kind)}`}>{line.kind}</span>
                <span className="log-message">{renderWithGlyphs(line.message, onGlyph)}</span>
              </div>
            ))}
          </div>
        </>
      )}
    </section>
  );
}
