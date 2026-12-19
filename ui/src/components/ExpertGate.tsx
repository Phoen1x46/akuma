import { useState } from 'react';

/** The closed door to the expert tweaks: a list of risks and a checkbox before «Открыть». */
export function ExpertGate({ onOpen }: { onOpen: () => void }) {
  const [agreed, setAgreed] = useState(false);
  return (
    <section className="tw-gate card card-crimson chamfer-lg smoke" data-testid="expert-gate" data-stagger>
      <span className="tw-gate-kanji" aria-hidden="true">危</span>
      <div className="tw-gate-body">
        <div className="kicker">Только если понимаешь, что делаешь</div>
        <h3 className="card-title">Экспертные твики</h3>
        <ul className="tw-gate-risks">
          <li>могут снизить защиту компьютера;</li>
          <li>могут замедлить отдельные программы или поиск;</li>
          <li>перед каждым изменением создаётся точка восстановления, и всё можно откатить.</li>
        </ul>
        <div className="tw-gate-actions">
          <label className="tw-gate-check">
            <input type="checkbox" checked={agreed} onChange={e => setAgreed(e.target.checked)} />
            <span>Я понимаю риски</span>
          </label>
          <button type="button" className="btn btn-white chamfer" disabled={!agreed} onClick={onOpen}>
            Открыть
          </button>
        </div>
      </div>
    </section>
  );
}
