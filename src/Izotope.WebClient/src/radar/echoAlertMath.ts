export function signatureKindLabel(signatureClass: string | null | undefined): string {
  const kind = (signatureClass ?? '').toLowerCase();
  if (kind.includes('star')) return 'ЗВЕЗДА';
  if (kind.includes('planet')) return 'ПЛАНЕТА';
  if (kind.includes('base') || kind.includes('station') || kind.includes('module')) return 'БАЗА';
  if (kind.includes('ship') || kind.includes('container') || kind.includes('drone')) return 'КОРАБЛЬ';
  return 'СИГНАЛ';
}

export function echoAlertSummary(alert: { kindLabel: string; bearingDeg: number }): string {
  const bearing = Number.isFinite(alert.bearingDeg) ? Math.round(alert.bearingDeg) % 360 : 0;
  return `ОБНАРУЖЕНО · ${alert.kindLabel} · ${bearing}°`;
}
