/** Чистые расчёты окна «Расщепление»: выход/потери/время и подписи причин. */
export function disintegrationAmounts(
  amount: bigint,
  yieldPermille: number,
): { output: bigint; loss: bigint } {
  const yieldBig = BigInt(Math.max(1, Math.min(1000, Math.trunc(yieldPermille) || 1)));
  const safeAmount = amount > 0n ? amount : 0n;
  const output = (safeAmount / 1000n) * yieldBig + ((safeAmount % 1000n) * yieldBig) / 1000n;
  return { output, loss: safeAmount - output };
}

export function disintegrationSeconds(amount: bigint, ratePerHour: bigint): bigint | null {
  if (amount <= 0n) return 0n;
  if (ratePerHour <= 0n) return null;
  return (amount * 3600n + ratePerHour - 1n) / ratePerHour;
}

export function disintegrationModeLabel(mode: string | null | undefined): string {
  switch (mode) {
    case 'own':
      return 'СВОЙ КОРАБЛЬ';
    case 'mounted':
      return 'МОДУЛЬ НА БОРТУ';
    case 'stationary':
      return 'СТАЦИОНАРНЫЙ ПРИБОР';
    default:
      return 'НЕТ ПРИБОРА';
  }
}

export function disintegrationReasonLabel(reason: string | null | undefined): string {
  switch (reason) {
    case 'no_property':
      return 'у сущности нет свойства или модуля расщепления';
    case 'no_mechanic':
      return 'механика disintegration не зарегистрирована';
    case 'no_cargo':
      return 'у источника нет свойства cargo';
    case 'no_source':
    case 'source_out_of_range':
      return 'источник сырья вне радиуса 5000';
    case 'no_input':
      return 'в источнике нет свободного шлака';
    case 'zero_rate':
      return 'нулевая скорость переработки';
    case 'invalid_parameters':
      return 'некорректные параметры свойства';
    case 'no_access':
      return 'нет доступа к источнику сырья';
    case 'already_started':
      return 'расщепление уже запущено';
    case 'insufficient_input':
      return 'недостаточно сырья для выбранного объёма';
    default:
      return reason && reason.length > 0 ? reason : '—';
  }
}
