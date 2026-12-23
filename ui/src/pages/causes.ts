// What a dip cause or an advice code means for the player, and what to do about it.

interface Cause {
  /** what happened, for the dip list */
  what: string;
  /** what to do, for advice */
  fix: string;
  kanji: string;
}

const CAUSES: Record<string, Cause> = {
  'gpu-thermal': { kanji: '熱', what: 'Видеокарта упёрлась в лимит температуры', fix: 'Почисти от пыли, проверь обдув корпуса, подними кривую вентиляторов.' },
  'gpu-power': { kanji: '電', what: 'Видеокарта упёрлась в лимит мощности', fix: 'Это нормально для тяжёлых сцен; ограничь FPS чуть ниже среднего, чтобы кадры шли ровнее.' },
  disk: { kanji: '盤', what: 'Подгрузка с диска', fix: 'Поставь игру на SSD и не качай ничего во время игры.' },
  ram: { kanji: '記', what: 'Не хватило оперативной памяти', fix: 'Закрой браузер и тяжёлые программы перед игрой.' },
  background: { kanji: '影', what: 'Нагружала процессор фоновая программа', fix: 'Совпадение по времени — ещё не доказательство. Сыграй матч без неё и сравни: если просадок станет меньше, закрывай её перед игрой.' },
  windows: { kanji: '窓', what: 'Нагружал процессор процесс Windows', fix: 'Совпадение по времени — ещё не доказательство. Обычно это обновление или проверка Защитника: если повторяется, дай им закончиться до игры. Закрывать процесс не нужно.' },
  cpu: { kanji: '脳', what: 'Упор в процессор', fix: 'Снизь настройки, нагружающие процессор: дальность прорисовки, толпы, физику.' },
  gpu: { kanji: '画', what: 'Упор в видеокарту', fix: 'Снизь разрешение рендера или тяжёлые эффекты: тени, сглаживание.' },
  unknown: { kanji: '謎', what: 'Причина не ясна', fix: 'Если повторяется — запиши ещё одну сессию для сравнения.' },
  stutters: { kanji: '揺', what: 'Частые рывки', fix: 'Ограничь FPS (в игре или в разделе NVIDIA) — кадры пойдут ровнее.' },
  'cpu-bound': { kanji: '脳', what: 'Игра в основном упирается в процессор', fix: 'Мощнее видеокарта тут не поможет; помогут настройки процессорной нагрузки.' },
};

export function causeOf(code: string): Cause {
  return CAUSES[code] ?? CAUSES.unknown;
}

/**
 * «в это время процессор нагружал discord (в 3 из 7 просадок)», otherwise the plain cause text.
 * A program busy near a dip is a coincidence in time, not a proven cause: the text says what was measured, not a verdict.
 */
export function dipText(cause: string, culprit: string | null, seenIn?: { dips: number; total: number }): string {
  const c = causeOf(cause);
  if (!((cause === 'background' || cause === 'windows') && culprit)) return c.what;
  const count = seenIn && seenIn.total > 1 ? ` (в ${seenIn.dips} из ${seenIn.total} ${seenIn.total % 10 === 1 && seenIn.total % 100 !== 11 ? 'просадки' : 'просадок'})` : '';
  return `в это время процессор нагружал ${culprit}${count} — влияние на FPS не подтверждено`;
}
