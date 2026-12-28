<script lang="ts">
  // The Tunero window: the app's navigation by places with its simple and its full view, the pages the demo plays, and
  // the window that asks before every change, all in the app's words.
  import { scale } from 'svelte/transition';
  import { backOut } from 'svelte/easing';
  import type { DesktopStrings } from '../../i18n/desktop-en.ts';
  import type { View } from '../../lib/demo-state.ts';
  import { useStore } from '../store.svelte.ts';
  import { animated } from '../motion.ts';
  import Icon from '../Icon.svelte';
  import type { AppStrings, Page } from './appKeys.ts';
  import { places, type Place } from './places.ts';
  import { handOff } from './focus.ts';
  import Overview from './Overview.svelte';
  import Fix from './Fix.svelte';
  import Tweaks from './Tweaks.svelte';
  import Startup from './Startup.svelte';
  import Apps from './Apps.svelte';
  import Changes from './Changes.svelte';
  import PlacePage from './PlacePage.svelte';
  import ChangeSheet from './ChangeSheet.svelte';

  let { app, copy, tweakCount, download, checks }: { app: AppStrings; copy: DesktopStrings['app']; tweakCount: number; download: string; checks: string } = $props();
  const store = useStore();

  // The page lives in the store, so the guided fix can turn it.
  const page = $derived(store.appPage);
  const full = $derived(store.view === 'full');
  let content: HTMLElement;
  $effect(() => {
    if (store.showTweak) go('tweaks');
  });

  // The icon of Changes pops when a change arrives there; the app shows no number.
  const bump = (node: Element) => scale(node, { start: 0.5, duration: animated(360), easing: backOut });

  function go(next: Page) {
    if (next !== 'fix' || page === 'fix') store.symptom = null;
    store.appPage = next;
    content?.scrollTo({ top: 0 });
    // A button on the page that led here is gone with it.
    void handOff(null, () => content?.querySelector<HTMLElement>('h1'));
  }

  /** The step only the owner of the PC can take, as the app's yellow number on the Overview counts it. */
  const needsYou = $derived(store.state.scanned ? store.demo.findings.filter((f) => f.fix === 'own').length : 0);
  const shown = $derived(places.filter((p) => full || !p.full));
  const views: { view: View; label: 'View_Simple' | 'View_Full'; hint: 'View_SimpleHint' | 'View_FullHint'; icon: 'tiles' | 'table' }[] = [
    { view: 'simple', label: 'View_Simple', hint: 'View_SimpleHint', icon: 'tiles' },
    { view: 'full', label: 'View_Full', hint: 'View_FullHint', icon: 'table' },
  ];
</script>

{#snippet entry(place: Place)}
  <button type="button" data-nav={place.page} data-changes={place.page === 'changes' ? '' : undefined} class={{ current: page === place.page }} aria-current={page === place.page ? 'page' : undefined} title={app[place.label]} onclick={() => go(place.page)}>
    {#if place.page === 'changes'}{#key store.undoable.length}<span class="pop" in:bump><Icon name={place.icon} size={16} /></span>{/key}
    {:else}<Icon name={place.icon} size={16} />{/if}
    <span class="label">{app[place.label]}</span>
    {#if place.page === 'overview' && needsYou > 0}<span class="badge" title={app.Dash_NeedYouOne} aria-hidden="true">{needsYou}</span>{/if}
  </button>
{/snippet}

<div class="app">
  <nav class="rail" aria-label="Tunero" inert={store.sheet !== null}>
    <div class="places">
      {#each shown.filter((p) => !p.footer) as place (place.page)}
        {#if place.line && full}<span class="line" aria-hidden="true"></span>{/if}
        {@render entry(place)}
      {/each}
      <span class="spacer"></span>
      {#each shown.filter((p) => p.footer) as place (place.page)}
        {#if place.line}<span class="line" aria-hidden="true"></span>{/if}
        {@render entry(place)}
      {/each}
    </div>
    <div class="view">
      <span class="view-title" id="view-title">{app.View_Title}</span>
      <div class="switch" role="group" aria-labelledby="view-title">
        {#each views as v (v.view)}
          <button type="button" data-auto="view:{v.view}" class={{ on: store.view === v.view }} aria-pressed={store.view === v.view} title="{app[v.label]}: {app[v.hint]}" onclick={() => store.setView(v.view)}
            ><span class="view-icon"><Icon name={v.icon} size={16} /></span><span class="label">{app[v.label]}</span></button
          >
        {/each}
      </div>
    </div>
  </nav>

  <div class="content" bind:this={content} inert={store.sheet !== null}>
    {#if page === 'overview'}
      <Overview {app} {copy} {go} {download} {checks} />
    {:else if page === 'fix'}
      <Fix {app} {copy} {go} />
    {:else if page === 'tweaks'}
      <Tweaks {app} {copy} {tweakCount} />
    {:else if page === 'startup'}
      <Startup {app} {copy} />
    {:else if page === 'apps'}
      <Apps {app} {copy} />
    {:else if page === 'changes'}
      <Changes {app} {copy} />
    {:else}
      <PlacePage {page} {app} {copy} />
    {/if}
  </div>

  {#if store.sheet}<ChangeSheet {app} sheet={store.sheet} />{/if}
</div>

<style>
  .app {
    position: relative;
    display: flex;
    flex: 1;
    min-height: 0;
    user-select: text;
  }

  .rail {
    display: flex;
    flex-direction: column;
    width: 228px;
    flex: none;
    min-height: 0;
    padding: 4px 4px 12px;
  }

  .places {
    display: flex;
    flex: 1;
    flex-direction: column;
    gap: 2px;
    min-height: 0;
    overflow-y: auto;
  }

  .line {
    flex: none;
    height: 1px;
    margin: 4px 12px;
    background: var(--stroke-strong);
  }

  .places button {
    position: relative;
    display: flex;
    align-items: center;
    gap: 16px;
    flex: none;
    height: 36px;
    padding: 0 12px;
    border: none;
    border-radius: var(--radius-sm);
    background: transparent;
    color: var(--ink);
    font: inherit;
    text-align: left;
  }

  .places button:hover {
    background: var(--stroke);
  }

  .places button.current {
    background: var(--stroke);
  }

  .places button.current::before {
    content: '';
    position: absolute;
    left: 0;
    top: 10px;
    bottom: 10px;
    width: 3px;
    border-radius: 2px;
    background: var(--accent);
  }

  .pop {
    display: grid;
  }

  .spacer {
    flex: 1;
  }

  .badge {
    margin-left: auto;
    min-width: 16px;
    padding: 0 4px;
    border-radius: 8px;
    background: #fce100;
    color: #000000;
    font-size: 11px;
    line-height: 16px;
    text-align: center;
  }

  :global([data-theme='light']) .badge {
    background: #9d5d00;
    color: #ffffff;
  }

  .view {
    flex: none;
    padding: 12px 8px 0;
  }

  .view-title {
    color: var(--ink-2);
    font-size: 12px;
  }

  .switch {
    display: flex;
    margin-top: 4px;
    padding: 3px;
    border: 1px solid var(--stroke);
    border-radius: 6px;
    background: var(--surface);
  }

  .switch button {
    flex: 1;
    height: 28px;
    padding: 0 4px;
    border: none;
    border-radius: var(--radius-sm);
    background: transparent;
    color: var(--ink);
    font: inherit;
  }

  .switch button:hover {
    background: var(--stroke);
  }

  .switch .on,
  .switch .on:hover {
    background: var(--accent);
    color: var(--accent-ink);
  }

  .view-icon {
    display: none;
  }

  .content {
    flex: 1;
    min-width: 0;
    overflow: auto;
    padding: 24px 32px 32px;
    border-top: 1px solid var(--stroke);
    border-left: 1px solid var(--stroke);
    border-top-left-radius: var(--radius);
    background: var(--surface);
  }

  .content :global(h1) {
    margin: 0 0 4px;
    font-family: var(--font-display);
    font-size: 28px;
    font-weight: 600;
    letter-spacing: -0.01em;
  }

  .content :global(.sub) {
    margin: 0 0 16px;
    color: var(--ink-2);
  }

  .content :global(.card) {
    padding: 16px 20px;
    border: 1px solid var(--stroke);
    border-radius: var(--radius);
    background: var(--surface-2);
  }

  .app :global(.btn) {
    display: inline-flex;
    align-items: center;
    gap: 8px;
    flex: none;
    height: 32px;
    padding: 0 12px;
    border: 1px solid var(--stroke-strong);
    border-radius: var(--radius-sm);
    background: var(--surface-2);
    color: var(--ink);
    font: inherit;
    white-space: nowrap;
  }

  .app :global(.btn:hover) {
    background: var(--stroke);
  }

  .app :global(.btn.primary) {
    border-color: var(--accent);
    background: var(--accent);
    color: var(--accent-ink);
  }

  .app :global(.btn.primary:hover) {
    filter: brightness(1.08);
  }

  /* A heading the focus is handed to (app/focus.ts) is a place, not a control: no ring. */
  .content :global([tabindex='-1']:focus) {
    outline: none;
  }

  .app :global(.btn[aria-disabled='true']),
  .app :global(.btn:disabled) {
    opacity: 0.5;
  }

  @media (max-width: 899px) {
    .rail {
      width: 52px;
    }

    /* Out of sight but still the buttons' names: the icons alone carry none. The title shows it on hover. */
    .label,
    .view-title {
      position: absolute;
      width: 1px;
      height: 1px;
      overflow: hidden;
      clip-path: inset(50%);
      white-space: nowrap;
    }

    .badge {
      position: absolute;
      top: 2px;
      right: 2px;
    }

    .view {
      padding: 8px 2px 0;
    }

    .switch {
      flex-direction: column;
      margin-top: 0;
    }

    .switch button {
      flex: none;
      padding: 0;
    }

    .view-icon {
      display: grid;
      place-items: center;
    }

    .content {
      padding: 16px;
    }
  }
</style>
