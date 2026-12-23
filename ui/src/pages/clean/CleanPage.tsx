import { useState } from 'react';
import { PageHeader } from '../../components/PageHeader';
import { JunkSection } from './JunkSection';
import { ProcessesSection } from './ProcessesSection';
import { RitualSection } from './RitualSection';
import { ServicesSection } from './ServicesSection';
import { StartupSection } from './StartupSection';
import './clean.css';

const SECTIONS = [
  { id: 'startup', label: 'Автозагрузка' },
  { id: 'services', label: 'Службы' },
  { id: 'processes', label: 'Процессы' },
  { id: 'junk', label: 'Очистка' },
  { id: 'ritual', label: 'Ритуал' },
] as const;

type SectionId = (typeof SECTIONS)[number]['id'];
const KEY = 'akuma.cleanSection';

/** «Исправить» on the home page leads right to the section with the problem. */
export const askSection = (id: SectionId) => sessionStorage.setItem(KEY, id);

function saved(): SectionId {
  const v = sessionStorage.getItem(KEY);
  return SECTIONS.some(s => s.id === v) ? (v as SectionId) : 'startup';
}

export function CleanPage() {
  const [section, setSection] = useState<SectionId>(saved);

  const pick = (id: SectionId) => {
    sessionStorage.setItem(KEY, id);
    setSection(id);
  };

  return (
    <div className="clean">
      <PageHeader title="Фон и очистка" kanji="浄" kicker="Изгнание лишнего">
        <p className="lead">
          Что запускается с Windows, что работает в фоне и сколько места занимает мусор. Настройки возвращаются одной кнопкой,
          а удаление и закрытие программ — <em>только после вопроса</em>.
        </p>
      </PageHeader>

      <div className="tw-cats cl-secs" role="group" aria-label="Разделы" data-stagger>
        {SECTIONS.map(s => (
          <button key={s.id} type="button" className={s.id === section ? 'tw-cat on' : 'tw-cat'} aria-pressed={s.id === section} onClick={() => pick(s.id)}>
            {s.label}
          </button>
        ))}
      </div>

      <div key={section} className="cl-body">
        {section === 'startup' ? <StartupSection />
          : section === 'services' ? <ServicesSection />
          : section === 'processes' ? <ProcessesSection />
          : section === 'junk' ? <JunkSection />
          : <RitualSection />}
      </div>
    </div>
  );
}
