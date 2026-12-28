// The places of the app's navigation rail and what each holds, as Views/PlaceRegistry.cs lists them: the order, the
// icons, which of them only the full view shows, and the app's own line on each section.
import type { IconName } from '../icons.ts';
import type { AppKey, Page } from './appKeys.ts';

export interface Section {
  title: AppKey;
  /** The app's line about it, where its page has one. */
  hint?: AppKey;
  /** Only in the full view. */
  full?: boolean;
  /** Playable in the demo. */
  live?: boolean;
  /** A card on the page of the section before it, not a section of its own. */
  card?: boolean;
}

export interface Place {
  page: Page;
  label: AppKey;
  icon: IconName;
  full?: boolean;
  /** At the bottom of the rail. */
  footer?: boolean;
  /** A thin line above it: in the full view only, in the footer in both. */
  line?: boolean;
  sections: Section[];
}

export const places: Place[] = [
  { page: 'overview', label: 'Nav_Dashboard', icon: 'home', sections: [{ title: 'Nav_Dashboard', live: true }] },
  {
    page: 'fix',
    label: 'Place_Fix',
    icon: 'wrench',
    sections: [
      { title: 'Section_Symptoms', hint: 'Section_SymptomsHint', live: true },
      { title: 'Section_Repairs', hint: 'Section_RepairsHint' },
      { title: 'Section_Network', hint: 'Section_NetworkHint', full: true },
    ],
  },
  {
    page: 'space',
    label: 'Place_Space',
    icon: 'broom',
    line: true,
    sections: [
      { title: 'Section_Cleanup', hint: 'Cleanup_Hint' },
      { title: 'Section_Storage', hint: 'Storage_PageHint' },
    ],
  },
  {
    page: 'apps',
    label: 'Place_Apps',
    icon: 'apps',
    sections: [
      { title: 'Programs_Title', hint: 'Programs_Hint' },
      { title: 'Section_WindowsApps', hint: 'Debloat_Hint', live: true },
      { title: 'Section_GetApps', hint: 'Apps_Hint' },
      { title: 'Drv_Title', hint: 'Drv_Hint', full: true },
      { title: 'Feat_Title', hint: 'Feat_Hint', full: true },
    ],
  },
  {
    page: 'startup',
    label: 'Nav_Startup',
    icon: 'rocket',
    line: true,
    sections: [
      { title: 'Section_StartPrograms', hint: 'Section_StartProgramsHint', live: true },
      { title: 'Section_Tasks', hint: 'Section_TasksHint', full: true },
      { title: 'Section_Services', hint: 'Svc_Hint', full: true },
      { title: 'Section_StartDrivers', hint: 'Section_StartDriversHint', full: true },
      { title: 'Section_StartMore', hint: 'Section_StartMoreHint', full: true },
      { title: 'Section_StartTimes', hint: 'Section_StartTimesHint', full: true },
      { title: 'Prio_Title', hint: 'Prio_Hint', full: true },
    ],
  },
  {
    page: 'tweaks',
    label: 'Nav_Tweaks',
    icon: 'options',
    sections: [
      { title: 'Nav_Tweaks', live: true },
      { title: 'PowerSleep_Title', hint: 'PowerSleep_Hint' },
      { title: 'Section_Setups', hint: 'Setups_Hint', full: true },
      { title: 'Section_PowerPlan', hint: 'PowerPlan_Hint', full: true },
    ],
  },
  {
    page: 'games',
    label: 'Nav_Games',
    icon: 'games',
    sections: [
      { title: 'Nav_Games', hint: 'Games_Hint' },
      { title: 'Trial_Title', hint: 'Trial_Hint', card: true },
      { title: 'Section_GraphicsDriver', hint: 'Section_GraphicsDriverHint', full: true },
    ],
  },
  {
    page: 'measure',
    label: 'Place_Measure',
    icon: 'speed',
    full: true,
    line: true,
    sections: [
      { title: 'Section_Speed', hint: 'Perf_Hint', full: true },
      { title: 'Delays_Title', hint: 'Delays_Hint', full: true },
    ],
  },
  {
    page: 'thisPc',
    label: 'Place_ThisPc',
    icon: 'desktop',
    full: true,
    sections: [
      { title: 'Health_Stability', full: true },
      { title: 'Health_Protection', hint: 'Health_ProtectionHint', full: true },
      { title: 'Section_Condition', full: true },
      { title: 'Section_Hardware', hint: 'Hw_Hint', full: true },
    ],
  },
  { page: 'reinstall', label: 'Nav_InstallMedia', icon: 'usb', full: true, sections: [{ title: 'Nav_InstallMedia', hint: 'Media_Intro', full: true }] },
  { page: 'changes', label: 'Nav_Changes', icon: 'history', footer: true, line: true, sections: [{ title: 'Nav_Changes', live: true }] },
  { page: 'settings', label: 'Nav_Settings', icon: 'gear', footer: true, sections: [{ title: 'Nav_Settings', hint: 'Settings_Hint' }] },
];

export const placeOf = (page: Page) => places.find((place) => place.page === page)!;
