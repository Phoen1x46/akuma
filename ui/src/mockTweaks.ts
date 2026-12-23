// Mock of the «Оптимизация» bridge: the same 26 tweaks as the C# catalog (ids, flags), short texts, state in memory.
import type { ManyResult, TweakCategory, TweakView, TweaksList } from './bridge';

type Seed = [id: string, category: TweakCategory, risk: TweakView['risk'], expert: boolean, restart: TweakView['restart'],
  needsAdmin: boolean, title: string, warning?: string];

const SEEDS: Seed[] = [
  ['gamedvr-off', 'games', 'low', false, 'none', false, 'Фоновая запись Xbox Game Bar'],
  ['hags-on', 'games', 'low', false, 'reboot', true, 'Аппаратное планирование GPU', 'Работает, только если видеокарта и драйвер это поддерживают.'],
  ['windowed-flip', 'games', 'low', false, 'none', false, 'Оптимизация оконных игр'],
  ['mouse-accel-off', 'games', 'low', false, 'signOut', false, 'Мышь без ускорения'],
  ['sticky-keys-off', 'games', 'low', false, 'signOut', false, 'Залипание клавиш по Shift×5'],
  ['fast-startup-off', 'system', 'low', false, 'none', true, 'Быстрый запуск'],
  ['start-web-off', 'system', 'low', false, 'signOut', true, 'Интернет-поиск в «Пуске»'],
  ['update-reboot-off', 'system', 'low', false, 'none', true, 'Перезагрузка после обновлений, пока ты в системе'],
  ['startup-delay-off', 'system', 'low', false, 'none', false, 'Пауза автозагрузки'],
  ['appraiser-off', 'system', 'medium', false, 'none', true, 'Фоновая проверка совместимости', 'Windows может не предложить переход на новую версию сама.'],
  ['telemetry-min', 'privacy', 'low', false, 'none', true, 'Телеметрия: минимум', 'В программе Windows Insider новые сборки приходить перестанут.'],
  ['ad-id-off', 'privacy', 'low', false, 'none', false, 'Рекламный идентификатор'],
  ['tailored-off', 'privacy', 'low', false, 'none', false, 'Персональные советы по данным диагностики'],
  ['activity-off', 'privacy', 'low', false, 'none', true, 'История действий'],
  ['suggestions-off', 'privacy', 'low', false, 'none', false, 'Реклама и автоустановка приложений'],
  ['recall-off', 'privacy', 'low', false, 'signOut', true, 'Recall (снимки экрана для ИИ)'],
  ['delivery-background', 'network', 'medium', false, 'none', true, 'Фоновые загрузки Windows до 20 %', 'Фоновые обновления и драйверы могут загружаться дольше.'],
  ['delivery-p2p-off', 'network', 'low', false, 'none', true, 'Раздача обновлений другим ПК'],
  ['spooler-off', 'services', 'low', false, 'none', true, 'Служба печати', 'Только если принтера нет.'],
  ['fax-off', 'services', 'low', false, 'none', true, 'Служба факсов'],
  ['maps-off', 'services', 'low', false, 'none', true, 'Загрузчик карт'],
  ['sysmain-off', 'services', 'high', true, 'none', true, 'SysMain (предзагрузка программ)', 'Программы и игры могут запускаться медленнее.'],
  ['search-index-off', 'services', 'high', true, 'none', true, 'Индексирование поиска', 'Поиск в «Пуске» и Проводнике станет медленным и неполным.'],
  ['hvci-off', 'system', 'high', true, 'reboot', true, 'Целостность памяти (защита ядра)', 'Защита от вредоносных драйверов выключится; некоторые античиты требуют её включить.'],
  ['cpu-mitigations-off', 'system', 'high', true, 'reboot', true, 'Защита от уязвимостей процессора', 'Заметно помогает только процессорам до 2019 года; компьютер станет уязвимее.'],
  ['wu-drivers-off', 'system', 'medium', true, 'none', true, 'Драйверы через Windows Update', 'Раздел «Драйверы» перестанет находить обновления через Windows Update.'],
];

let tweaks: TweakView[] | null = null;

function all(): TweakView[] {
  tweaks ??= SEEDS.map(([id, category, risk, expert, restart, needsAdmin, title, warning]) => ({
    id, category, risk, expert, restart, needsAdmin, title,
    what: `Что делает «${title}» — коротко и простыми словами.`,
    effect: 'Понятный эффект без мифов.',
    warning: warning ?? null,
    // a few already set elsewhere, so the page is not all one state
    state: id === 'fax-off' ? 'unavailable' : id === 'sticky-keys-off' ? 'applied' : id === 'mouse-accel-off' ? 'partial' : 'notApplied',
    canRevert: false,
    atDefault: id !== 'sticky-keys-off' && id !== 'mouse-accel-off',
    appliedAt: null,
  }));
  return tweaks;
}

interface TweakMockOptions { win10?: boolean; notAdmin?: boolean; restorePoint?: 'created' | 'recent' | 'disabled' | 'failed'; revertHalf?: string }

function find(id: string | undefined): TweakView {
  const t = all().find(x => x.id === id);
  if (!t) throw new Error(`Нет твика ${id}`);
  return t;
}

function set(t: TweakView, patch: Partial<TweakView>): TweakView {
  Object.assign(t, patch);
  return { ...t };
}

function rights(t: TweakView, o: TweakMockOptions) {
  if (t.needsAdmin && o.notAdmin) throw new Error('Нужны права администратора');
}

const applied = (t: TweakView) => set(t, { state: 'applied', canRevert: true, atDefault: false, appliedAt: t.appliedAt ?? new Date().toISOString() });

export function tweaksInvoke(method: string, params: unknown, o: TweakMockOptions): unknown {
  const p = (params ?? {}) as { id?: string; ids?: string[]; skipRestorePoint?: boolean };
  switch (method) {
    case 'tweaks.list': {
      const list: TweaksList = { admin: !o.notAdmin, windows: o.win10 ? 10 : 11, journalBroken: false, tweaks: all().filter(t => !o.win10 || !['windowed-flip', 'recall-off'].includes(t.id)).map(t => ({ ...t })) };
      return list;
    }
    case 'tweaks.apply': {
      const t = find(p.id);
      if (t.expert) throw new Error('Экспертные твики применяются с точкой восстановления');
      rights(t, o);
      return applied(t);
    }
    case 'tweaks.revert': {
      const t = find(p.id);
      rights(t, o);
      if (!t.canRevert) throw new Error('Нечего откатывать');
      if (t.id === o.revertHalf) { set(t, { state: 'partial' }); throw new Error('Не все настройки удалось вернуть'); }
      return set(t, { state: 'notApplied', canRevert: false, atDefault: true, appliedAt: null });
    }
    case 'tweaks.reset': {
      const t = find(p.id);
      rights(t, o);
      return set(t, { state: 'notApplied', atDefault: true, canRevert: t.canRevert || t.state !== 'notApplied' });
    }
    case 'tweaks.applyMany': {
      const list = (p.ids ?? []).map(find);
      if (list.some(t => t.needsAdmin && o.notAdmin)) throw new Error('Нужны права администратора');
      const point = p.skipRestorePoint ? 'skipped' : o.restorePoint ?? 'created';
      if (point === 'disabled' || point === 'failed') return { restorePoint: point, applied: null, failed: [] } satisfies ManyResult;
      return { restorePoint: point, applied: list.map(applied), failed: [] } satisfies ManyResult;
    }
  }
  return undefined;
}
