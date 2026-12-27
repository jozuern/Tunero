// The icons of the symptoms the demo has, as Catalog/Data/symptoms.json names them (HourglassHalf24 and so on).
import type { IconName } from '../icons.ts';

export const symptomIcons: Record<string, IconName> = {
  gamesStutter: 'gamesBig',
  slowPc: 'hourglass',
  slowStart: 'powerBig',
  driveFull: 'storage',
  loudOrHot: 'temperature',
  crashes: 'errorCircle',
};
