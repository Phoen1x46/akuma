import { OniMask } from '../components/OniMask';
import { PageHeader } from '../components/PageHeader';
import type { TabDef } from '../tabs';
import './stub.css';

const PLANS: Partial<Record<TabDef['id'], string[]>> = {
  games: ['Автоматическая запись игровых сессий', 'FPS, 1% и 0,1% low, рывки в минуту', 'Причина каждой просадки и виновник', 'Сессии-карточки с рангом от S до D'],
  tweaks: ['Твики Windows простыми словами', 'Откат и «по умолчанию» для каждого', 'Точка восстановления перед применением', 'Экспертный раздел за предупреждением'],
};

export function StubPage({ tab }: { tab: TabDef }) {
  const items = PLANS[tab.id] ?? [];
  return (
    <div className="stub">
      <PageHeader title={tab.label} kanji={tab.kanji} kicker="Скоро">
        <p className="lead">Раздел появится в следующей версии. Вот что демон уже точит:</p>
      </PageHeader>
      <ol className="stub-list">
        {items.map((s, i) => (
          <li key={s} className="card chamfer" data-stagger>
            <span className="stub-num">0{i + 1}</span>
            <span>{s}</span>
          </li>
        ))}
      </ol>
      <div className="stub-panel card-crimson chamfer-lg smoke" data-stagger>
        <OniMask size={120} className="stub-mask" />
        <div>
          <div className="stub-panel-title">Демон точит этот клинок</div>
          <div className="stub-panel-text">Раздел «{tab.label}» уже спроектирован и войдёт в одно из ближайших обновлений Akuma.</div>
        </div>
        <span className="stub-panel-kanji" aria-hidden="true">{tab.kanji}</span>
      </div>
    </div>
  );
}
