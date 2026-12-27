<script lang="ts">
  // The line at the bottom of a page: what else the app has at this place that the demo does not play, and in the simple
  // view the way to the full one, as in the app (View_MoreHere).
  import type { DesktopStrings } from '../../i18n/desktop-en.ts';
  import { useStore } from '../store.svelte.ts';
  import { handOff } from './focus.ts';
  import { placeOf } from './places.ts';
  import { fill, type AppStrings, type Page } from './appKeys.ts';

  let { page, app, copy, more, listed = false }: { page: Page; app: AppStrings; copy: DesktopStrings['app']; /** What the full view adds here, in place of the app's line. */ more?: string; /** The page lists what the demo does not play itself. */ listed?: boolean } = $props();
  const store = useStore();
  const full = $derived(store.view === 'full');
  const names = (inFull: boolean) => placeOf(page).sections.filter((s) => !s.live && Boolean(s.full) === inFull).map((s) => app[s.title]);
  const missing = $derived(listed ? [] : [...names(false), ...(full ? names(true) : [])]);
  const inFull = $derived(names(true));

  function showAll(event: Event) {
    void handOff(event.currentTarget, () => document.querySelector<HTMLElement>('[data-window="tunero"] .content h1'));
    store.setView('full');
  }
</script>

{#if missing.length > 0 || (!full && (more || inFull.length > 0))}
  <footer>
    {#if missing.length > 0}<p>{fill(copy.alsoHere, missing.join(', '))}</p>{/if}
    {#if !full && (more || inFull.length > 0)}
      <p>
        {more ?? fill(app.View_MoreHere, inFull.join(', '))}
        <button type="button" onclick={showAll}>{app.View_ShowFull}</button>
      </p>
    {/if}
  </footer>
{/if}

<style>
  footer {
    margin-top: 24px;
    padding-top: 12px;
    border-top: 1px solid var(--stroke);
    color: var(--ink-2);
    font-size: 12px;
  }

  p {
    margin: 0 0 4px;
  }

  button {
    padding: 0;
    border: none;
    background: none;
    color: var(--accent);
    font: inherit;
    text-decoration: underline;
    text-underline-offset: 2px;
  }
</style>
