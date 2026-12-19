import type { TabId } from '../tabs';

export interface PageProps {
  go: (id: TabId) => void;
}
