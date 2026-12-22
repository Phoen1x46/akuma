// «Главная» opens one recorded match in «Игры»: the tab switch carries no parameters, so the id waits here.
let waiting: string | null = null;

export const askSession = (id: string) => { waiting = id; };
export const askedSession = () => waiting;
export const sessionOpened = () => { waiting = null; };
