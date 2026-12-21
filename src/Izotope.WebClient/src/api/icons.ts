export function entityIconUrl(entityId: string | number): string {
  return `/api/icon/${encodeURIComponent(String(entityId))}`;
}

export function substanceIconUrl(ledgerId: string | number): string {
  return `/api/icons/substance/${encodeURIComponent(String(ledgerId))}`;
}

export function playerPortraitUrl(playerId?: string | number | null): string {
  if (playerId == null || playerId === '') return '/api/player/portrait';
  return `/api/player/${encodeURIComponent(String(playerId))}/portrait`;
}
