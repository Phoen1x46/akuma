import type { DriversProgress } from '../../bridge';

const TEXT: Record<DriversProgress['source'], Record<DriversProgress['stage'], string>> = {
  nvidia: {
    restore: 'Создаю точку восстановления',
    download: 'Скачиваю установщик с сервера NVIDIA',
    verify: 'Проверяю подпись NVIDIA',
    install: 'Запускаю установщик NVIDIA',
  },
  wu: {
    restore: 'Создаю точку восстановления',
    download: 'Windows Update скачивает драйверы',
    verify: 'Windows Update проверяет драйверы',
    install: 'Windows Update устанавливает драйверы',
  },
};

/** What an install is doing right now; an NVIDIA download can be stopped. */
export function ProgressBar({ progress, onCancel }: { progress: DriversProgress; onCancel: () => void }) {
  const counting = progress.stage === 'download' && progress.source === 'nvidia';
  return (
    <div className="drv-progress chamfer" data-testid="drv-progress" role="progressbar"
      aria-valuenow={progress.percent} aria-valuemin={0} aria-valuemax={100} aria-label={TEXT[progress.source][progress.stage]}>
      <span className="drv-progress-text">{TEXT[progress.source][progress.stage]}{counting ? ` · ${progress.percent}%` : '…'}</span>
      {counting && <button type="button" className="btn btn-white chamfer" onClick={onCancel}>Отменить</button>}
      <span className="drv-progress-bar"><span style={{ width: `${progress.percent}%` }} /></span>
    </div>
  );
}
