export type TabId = 'home' | 'games' | 'monitor' | 'tweaks' | 'clean' | 'drivers' | 'nvidia' | 'settings';

export interface TabDef {
  id: TabId;
  label: string;
  kanji: string;
}

export const TABS: TabDef[] = [
  { id: 'home', label: 'Главная', kanji: '家' },
  { id: 'games', label: 'Игры', kanji: '戦' },
  { id: 'monitor', label: 'Мониторинг', kanji: '眼' },
  { id: 'tweaks', label: 'Оптимизация', kanji: '力' },
  { id: 'clean', label: 'Фон и очистка', kanji: '浄' },
  { id: 'drivers', label: 'Драйверы', kanji: '魂' },
  { id: 'nvidia', label: 'NVIDIA', kanji: '緑' },
  { id: 'settings', label: 'Настройки', kanji: '道' },
];

const KEY = 'akuma.tab';

export function loadTab(): TabId {
  const saved = localStorage.getItem(KEY);
  return TABS.some(t => t.id === saved) ? (saved as TabId) : 'home';
}

export function saveTab(id: TabId) {
  localStorage.setItem(KEY, id);
}
