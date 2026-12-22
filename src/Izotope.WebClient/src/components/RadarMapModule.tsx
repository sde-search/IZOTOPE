import { useAppStore } from '../store';
import { PolarRadarCanvas } from './PolarRadarCanvas';

/** Содержимое плавающего окна КАРТА: полярный радар внутри окна. */
export function RadarMapModule() {
  const radar = useAppStore((s) => s.radar);
  const fuel = useAppStore((s) => s.fuel);
  const pending = useAppStore((s) => s.pending);
  const highlightGlyph = useAppStore((s) => s.highlightGlyph);
  const timeOffsetMs = useAppStore((s) => s.timeOffsetMs);
  const setCourse = useAppStore((s) => s.setCourse);
  const setHeading = useAppStore((s) => s.setHeading);
  const setPointCourse = useAppStore((s) => s.setPointCourse);
  const busy = pending.some((item) =>
    ['Курс по глифу', 'Курс в точку', 'Курс по азимуту', 'Импульс сканера', 'Сообщение в эфир', 'Посадка на планету', 'Взлёт с планеты'].includes(item.label));
  const serverNow = () => Date.now() + timeOffsetMs;

  return (
    <div className="module-stack map-window-grid">
      <PolarRadarCanvas
        snapshot={radar}
        fuel={fuel}
        serverNow={serverNow}
        highlightGlyph={highlightGlyph}
        pending={pending.length > 0}
        busy={busy}
        onCourse={(glyph) => void setCourse(glyph)}
        onPointCourse={(bearingMillideg, distance) => void setPointCourse(bearingMillideg, distance)}
        onHeading={(deg, hours) => void setHeading(deg, hours)}
      />
    </div>
  );
}
