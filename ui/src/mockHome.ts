// Mock of «Главная» health: a PC with a few things to fix and some seals earned.
import type { HealthIssue, HealthView, SealView } from './bridge';

export interface HomeMockOptions { perfectPc?: boolean; newSeal?: boolean; healthFails?: boolean; healthUnread?: boolean }

const ISSUES: HealthIssue[] = [
  { key: 'drivers', title: 'Проблемные устройства: 1', text: 'Устройство с ошибкой или без драйвера может работать плохо или не работать вовсе.', penalty: 15, tab: 'drivers' },
  { key: 'junk', title: 'Мусора: 2,4 ГБ', text: 'Временные файлы, старые обновления и кэш, которые можно удалить без вреда.', penalty: 6, tab: 'clean' },
  { key: 'tweaks', title: 'Можно применить игровые твики: 4', text: 'Необязательные настройки Windows для игр — каждый можно откатить.', penalty: 0, tab: 'tweaks' },
];

const seal = (id: string, kanji: string, title: string, text: string, at: string | null): SealView => ({ id, kanji, title, text, at });
const SEALS: SealView[] = [
  seal('first-blade', '刃', 'Первый клинок', 'Применить первый твик', '2026-12-08T19:40:00+03:00'),
  seal('ten-battles', '十', 'Десять битв', 'Записать 10 игровых сессий', '2026-12-09T18:02:00+03:00'),
  seal('flawless', '極', 'Безупречный бой', 'Сыграть сессию с рангом S', '2026-12-08T22:15:00+03:00'),
  seal('clean-house', '浄', 'Чистый дом', 'Оставить меньше 300 МБ мусора', null),
  seal('light-start', '速', 'Лёгкий старт', 'Оставить в автозагрузке 5 программ или меньше', null),
  seal('strong-soul', '魂', 'Крепкая душа', 'Ни одного проблемного устройства', null),
  seal('green-demon', '緑', 'Зелёный демон', 'Изменить настройку NVIDIA', null),
  seal('guardian', '守', 'Страж', 'Довести здоровье ПК до 90', null),
];

let stamped = false;

export async function homeInvoke(params: unknown, o: HomeMockOptions): Promise<HealthView> {
  await new Promise(r => setTimeout(r, 300));
  if (o.healthFails) throw new Error('Windows не ответила на запрос сведений об устройствах');
  const fresh = (params as { fresh?: boolean } | undefined)?.fresh;
  const now = new Date().toISOString();
  const unread = o.healthUnread ? ['устройства', 'автозагрузку'] : [];
  if (o.perfectPc) {
    const all = SEALS.map(s => ({ ...s, at: s.at ?? now }));
    return { score: 100, verdict: 'Демон доволен', issues: [], seals: all, newSeals: [], checkedAt: now, unread };
  }
  const issues = ISSUES;
  const score = 100 - issues.reduce((a, i) => a + i.penalty, 0);
  let seals = SEALS;
  let newSeals: SealView[] = [];
  if (o.newSeal) {
    seals = SEALS.map(s => (s.id === 'green-demon' ? { ...s, at: now } : s));
    if (!stamped || fresh) newSeals = seals.filter(s => s.id === 'green-demon');
    stamped = true;
  }
  return { score, verdict: score >= 85 ? 'Демон доволен' : score >= 60 ? 'Есть над чем поработать' : 'Демону нужна помощь', issues, seals, newSeals, checkedAt: now, unread };
}
