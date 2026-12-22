import { useAppStore } from '../store';
import { RadarTargetCard } from './RadarTargetCard';

/** Отдельный слой карточки цели поверх окон: не обрезается размерами окна КАРТА. */
export function RadarTargetOverlay() {
  const target = useAppStore((s) => s.activeTarget);
  const observer = useAppStore((s) => s.radar?.observer ?? null);
  const fuel = useAppStore((s) => s.fuel);
  const pending = useAppStore((s) => s.pending);
  const setCourse = useAppStore((s) => s.setCourse);
  const closeActiveTarget = useAppStore((s) => s.closeActiveTarget);
  if (!target) return null;
  const busy = pending.some((item) =>
    ['Курс по глифу', 'Курс в точку', 'Курс по азимуту', 'Импульс сканера', 'Сообщение в эфир', 'Остановка корабля', 'Посадка на планету', 'Взлёт с планеты'].includes(item.label));
  return (
    <div className="target-card-layer" aria-label="Карточка выбранной цели">
      <RadarTargetCard
        target={target}
        observer={observer}
        fuel={fuel}
        busy={busy}
        onCourse={(glyph, targetEntityId) => void setCourse(glyph, undefined, targetEntityId)}
        onClose={closeActiveTarget}
      />
    </div>
  );
}
