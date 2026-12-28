<script lang="ts">
  // Changes: every setting Tunero changed, newest first, each with Undo, and Undo all, which rewinds the desktop step by
  // step. The full view adds the exact name, the values and the explanation page.
  import { fade } from 'svelte/transition';
  import type { DesktopStrings } from '../../i18n/desktop-en.ts';
  import { changeWords, itemOf, nameOf, type Change } from '../../lib/demo-state.ts';
  import { changeKey } from '../../lib/sheet.ts';
  import { useStore } from '../store.svelte.ts';
  import { animated } from '../motion.ts';
  import Icon from '../Icon.svelte';
  import Writes from './Writes.svelte';
  import { fill, type AppStrings } from './appKeys.ts';
  import { handOff } from './focus.ts';

  let { app, copy }: { app: AppStrings; copy: DesktopStrings['app'] } = $props();
  const store = useStore();
  const demo = store.demo;
  const full = $derived(store.view === 'full');
  const name = (change: Change) => nameOf(changeWords(demo, change), store.view);
  const entries = $derived([...store.undoable].reverse());

  /** The page's title: where the keyboard focus goes when the list it was in is empty. */
  let title: HTMLElement;
  let list: HTMLElement | undefined = $state();
  /** The Undo of the entry that took the place of the one undone. */
  const nextUndo = (index: number) => () => {
    const rest = [...(list?.querySelectorAll<HTMLElement>('[data-undo]') ?? [])];
    return rest[Math.min(index, rest.length - 1)] ?? title;
  };

  const undoAll = () => store.ask({ kind: 'undo', changes: entries, title: app.UndoAll_Title, text: app.UndoAll_Text }, () => title);

  function showAll(event: Event) {
    void handOff(event.currentTarget, () => title);
    store.setView('full');
  }

  const motion = (node: Element) => fade(node, { duration: animated(160) });
</script>

<header class="head">
  <div>
    <h1 bind:this={title} tabindex="-1">{app.Changes_Title}</h1>
    <p class="sub">{app.Changes_Hint}</p>
  </div>
  <button type="button" class="btn" disabled={entries.length === 0} onclick={undoAll}>
    <Icon name="undo" size={16} />{app.Changes_UndoAll}
  </button>
</header>

{#if entries.length === 0}
  <p class="empty">{app.Changes_Empty}</p>
{:else}
  <h2>{entries.length === 1 ? fill(app.Changes_GroupDayOne, app.Past_Days1) : fill(app.Changes_GroupDay, app.Past_Days1, entries.length)}</h2>
  <ul bind:this={list}>
    {#each entries as change, index (changeKey(change))}
      {const item = $derived(itemOf(demo, change))}
      <li class="card" out:motion>
        <span class="mark"><Icon name="check" size={20} /></span>
        <div class="text">
          <strong>{name(change)}</strong>
          {#if full}
            <details>
              <summary>{item.writes.length === 1 ? app.Changes_EntriesOne : fill(app.Changes_Entries, item.writes.length)}</summary>
              <Writes writes={item.writes} {copy} ondive={(write) => (store.dive = { title: name(change), write })} />
            </details>
            {#if item.page}<a href={item.page} target="_blank" rel="noopener">{copy.explained}</a>{/if}
          {/if}
        </div>
        <button type="button" class="btn" data-undo={changeKey(change)} aria-label={fill(app.Changes_UndoName, name(change))} onclick={() => store.ask({ kind: 'undo', changes: [change] }, nextUndo(index))}>{app.Tweak_Undo}</button>
      </li>
    {/each}
  </ul>
{/if}

{#if !full}
  <p class="more">{app.Changes_MoreInFull} <button type="button" onclick={showAll}>{app.View_ShowFull}</button></p>
{/if}

<style>
  .head {
    display: flex;
    flex-wrap: wrap;
    justify-content: space-between;
    align-items: flex-start;
    gap: 8px 16px;
  }

  .head > div {
    flex: 1 1 260px;
  }

  h2 {
    margin: 8px 0;
    font-size: 16px;
    font-weight: 600;
  }

  ul {
    display: grid;
    gap: 4px;
    margin: 0;
    padding: 0;
    list-style: none;
  }

  li {
    display: flex;
    align-items: center;
    gap: 16px;
    padding: 10px 16px !important;
  }

  .mark {
    flex: none;
    align-self: flex-start;
    margin-top: 2px;
    color: var(--ok);
  }

  .text {
    flex: 1;
    min-width: 0;
  }

  .text strong {
    font-weight: 400;
  }

  summary,
  .text a {
    color: var(--ink-2);
    font-size: 12px;
  }

  summary {
    padding: 4px 0;
  }

  .text a {
    display: inline-block;
    padding: 4px 0;
    color: var(--accent);
  }

  .empty {
    color: var(--ink-2);
  }

  .more {
    margin: 24px 0 0;
    padding-top: 12px;
    border-top: 1px solid var(--stroke);
    color: var(--ink-2);
    font-size: 12px;
  }

  .more button {
    padding: 0;
    border: none;
    background: none;
    color: var(--accent);
    font: inherit;
    text-decoration: underline;
    text-underline-offset: 2px;
  }
</style>
