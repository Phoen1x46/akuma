import type { ReactNode } from 'react';

// Big condensed heading with horizontal motion-blur ghost, like the reference titles.
export function PageHeader({ title, kanji, kicker, children }: { title: string; kanji: string; kicker?: string; children?: ReactNode }) {
  const upper = title.toUpperCase();
  return (
    <div className="page-header" data-stagger>
      <span className="watermark" aria-hidden="true">{kanji}</span>
      {kicker && <div className="kicker">{kicker}</div>}
      <h1 className="blur-title page-title" data-text={upper}>
        <span>{upper}</span>
      </h1>
      {children}
    </div>
  );
}
