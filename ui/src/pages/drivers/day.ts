/** 01.12.2026 */
export const day = (iso: string | null) => (iso ? new Date(iso).toLocaleDateString('ru-RU') : '');
