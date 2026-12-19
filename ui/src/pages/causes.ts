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
  background: { kanji: '影', what: 'Мешала фоновая программа', fix: 'Закрой её перед игрой или убери из автозагрузки.' },
  windows: { kanji: '窓', what: 'Мешал процесс Windows', fix: 'Это часть Windows, закрывать её не нужно: обычно это обновление или проверка Защитника — дай им закончиться до игры.' },
  cpu: { kanji: '脳', what: 'Упор в процессор', fix: 'Снизь настройки, нагружающие процессор: дальность прорисовки, толпы, физику.' },
  gpu: { kanji: '画', what: 'Упор в видеокарту', fix: 'Снизь разрешение рендера или тяжёлые эффекты: тени, сглаживание.' },
  unknown: { kanji: '謎', what: 'Причина не ясна', fix: 'Если повторяется — запиши ещё одну сессию для сравнения.' },
  stutters: { kanji: '揺', what: 'Частые рывки', fix: 'Ограничь FPS (в игре или в разделе NVIDIA) — кадры пойдут ровнее.' },
  'cpu-bound': { kanji: '脳', what: 'Игра в основном упирается в процессор', fix: 'Мощнее видеокарта тут не поможет; помогут настройки процессорной нагрузки.' },
};

export function causeOf(code: string): Cause {
  return CAUSES[code] ?? CAUSES.unknown;
}

/** «Мешала фоновая программа chrome», otherwise the plain cause text. */
export function dipText(cause: string, culprit: string | null): string {
  const c = causeOf(cause);
  return (cause === 'background' || cause === 'windows') && culprit ? `${c.what} ${culprit}` : c.what;
}
