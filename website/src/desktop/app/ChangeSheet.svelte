<script lang="ts">
  // The window for every change (the app's Views/ConfirmWindow.xaml): it asks with a tick for each change, shows how far
  // they are, and then the result with Undo. The store opens and runs it (lib/sheet.ts), so the desktop behind it answers
  // each change while its row gets its mark. Removing apps only asks here, as in the app.
  import { tick } from 'svelte';
  import { fade, fly } from 'svelte/transition';
  import { cubicOut } from 'svelte/easing';
  import { useStore } from '../store.svelte.ts';
  import { animated } from '../motion.ts';
  import Icon from '../Icon.svelte';
  import Values from './Values.svelte';
  import { changeWords, itemOf, nameOf, isApplied, type Change } from '../../lib/demo-state.ts';
  import { afterSignOut, changeKey, doneCount, looksOf, markOf, tickedChanges, type Mark, type Sheet } from '../../lib/sheet.ts';
  import { fill, type AppKey, type AppStrings } from './appKeys.ts';

  let { app, sheet }: { app: AppStrings; sheet: Sheet } = $props();
  const store = useStore();
  const demo = store.demo;
  const full = $derived(store.view === 'full');

  const undoing = $derived(sheet.kind === 'undo');
  const several = $derived(sheet.changes.length > 1);
  const ticked = $derived(tickedChanges(sheet));
  /** While they run and after, only what was ticked is there. */
  const rows = $derived(sheet.phase === 'ask' ? sheet.changes : ticked);
  const done = $derived(doneCount(sheet, store.state));
  const name = (change: Change) => nameOf(changeWords(demo, change), store.view);
  const item = (change: Change) => itemOf(demo, change);
  /** One text for one of them, another with their number for several. */
  const count = (key: 'Sheet_Go' | 'Sheet_GoUndo' | 'Sheet_DoneImproved' | 'Sheet_DoneChanged' | 'Sheet_DoneUndone', n: number) =>
    n === 1 ? app[`${key}One` as AppKey] : fill(app[key], n);

  // Exact values are open from the start in the full view, as in the app.
  let shown = $state<boolean | null>(null);
  const values = $derived(shown ?? full);
  const only = $derived(sheet.changes[0]);

  const title = $derived(
    sheet.kind === 'remove'
      ? several
        ? app.Debloat_ConfirmSelectedTitle
        : fill(app.Debloat_ConfirmTitle, name(only))
      : sheet.phase === 'running'
        ? undoing
          ? several
            ? app.Work_UndoAll
            : app.Work_UndoOne
          : ticked.length > 1
            ? app.Work_Apply
            : app.Work_ApplyOne
        : sheet.phase === 'done'
          ? undoing || done === 0
            ? count('Sheet_DoneUndone', ticked.length)
            : count(sheet.improves && several ? 'Sheet_DoneImproved' : 'Sheet_DoneChanged', done)
          : several
            ? (sheet.title ?? '')
            : undoing
              ? fill(app.Sheet_UndoTitle, name(only))
              : name(only),
  );
  const text = $derived(several ? sheet.text : undoing ? app.Sheet_UndoOne : changeWords(demo, only).notice);
  const removal = $derived(
    fill(several ? app.Debloat_ConfirmSelected : app.Debloat_ConfirmText, sheet.changes.map(name).join(', '))
      .split('\n')
      .filter(Boolean),
  );
  const looks = $derived(undoing ? [] : looksOf(demo, ticked).map((area) => app[`Sheet_Look${area}` as AppKey]));
  /** Removed apps stay removed when everything else is undone: the question says which. */
  const gone = $derived(undoing && several ? store.state.applied.filter((c) => c.kind === 'app').map(name) : []);
  const later = $derived(undoing ? [] : afterSignOut(demo, ticked.filter((c) => isApplied(store.state, c))).map(name));
  const go = $derived(
    sheet.kind === 'remove'
      ? app.Debloat_Remove
      : several
        ? ticked.length === 0
          ? app.Sheet_GoNone
          : count(undoing ? 'Sheet_GoUndo' : 'Sheet_Go', ticked.length)
        : undoing
          ? app.Confirm_Undo
          : app.Confirm_Apply,
  );

  const markIcons = { waiting: 'ring', running: 'sync', done: 'doneRing', undone: 'undo' } as const;
  const markTexts: Record<Mark, AppKey> = { waiting: 'Sheet_MarkWaiting', running: 'Sheet_MarkRunning', done: 'Sheet_MarkDone', undone: 'Sheet_MarkUndone' };

  let all: HTMLInputElement | undefined = $state();
  $effect(() => {
    if (all) all.indeterminate = ticked.length > 0 && ticked.length < sheet.changes.length;
  });

  // The focus follows the window: its main button when it asks, the window while it works, Done under the result.
  let box: HTMLElement;
  $effect(() => {
    const phase = sheet.phase;
    void tick().then(() => (phase === 'running' ? box : box?.querySelector<HTMLElement>('.go'))?.focus({ preventScroll: true }));
  });

  function onKeydown(event: KeyboardEvent) {
    if (event.key === 'Escape') {
      // Only this window closes, not the Tunero window under it.
      event.stopPropagation();
      store.closeSheet();
      return;
    }
    // The Tab key stays in the window: what lies under it does not answer meanwhile.
    if (event.key !== 'Tab') return;
    const stops = [...box.querySelectorAll<HTMLElement>('button:not(:disabled), input')];
    const edge = event.shiftKey ? stops[0] : stops.at(-1);
    if (stops.length === 0) event.preventDefault();
    else if (document.activeElement === edge || document.activeElement === box) {
      event.preventDefault();
      (event.shiftKey ? stops.at(-1) : stops[0])!.focus();
    }
  }
</script>

<div class="smoke" transition:fade={{ duration: animated(140) }}>
  <!-- svelte-ignore a11y_no_noninteractive_element_interactions -->
  <div
    class={['sheet', { small: sheet.kind === 'remove' }]}
    data-sheet={sheet.phase}
    bind:this={box}
    role="dialog"
    aria-modal="true"
    aria-labelledby="sheet-title"
    tabindex="-1"
    onkeydown={onKeydown}
    in:fly={{ y: animated(12), duration: animated(220), easing: cubicOut }}
  >
    <div class="main">
      {#if sheet.phase === 'done'}
        <div class="result">
          <span class={['seal', { quiet: undoing || done === 0 }]}><Icon name={undoing || done === 0 ? 'undo' : 'tick'} size={24} /></span>
          <div>
            <h2 id="sheet-title">{title}</h2>
            {#if !undoing && done > 0}<p class="text">{app.Sheet_WillNotice}</p>{/if}
          </div>
        </div>
      {:else}
        <h2 id="sheet-title">{title}</h2>
      {/if}

      {#if sheet.kind === 'remove'}
        {#each removal as line (line)}<p class="text">{line}</p>{/each}
      {:else if sheet.phase === 'running'}
        <div class="progress" role="progressbar" aria-label={title} aria-valuemin="0" aria-valuemax={ticked.length} aria-valuenow={done}>
          <span style:width="{(done / ticked.length) * 100}%"></span>
        </div>
        <p class="count" aria-hidden="true">{fill(app.Work_Count, Math.min(done + 1, ticked.length), ticked.length)}</p>
      {:else if sheet.phase === 'ask'}
        <p class="text">{text}</p>
        {#if !undoing && afterSignOut(demo, ticked).length > 0}<p class="tags"><span class="tag">{demo.signOutTag}</span></p>{/if}
        {#if looks.length > 0}<p class="looks"><Icon name="desktop" size={20} />{fill(app.Sheet_Looks, looks.join(', '))}</p>{/if}
        {#if sheet.first}<p class="note"><Icon name="info" size={16} />{app.Confirm_RestorePointOn}</p>{/if}
        {#if gone.length > 0}<p class="note"><Icon name="info" size={16} />{fill(app.Sheet_AppsGone, gone.join(', '))}</p>{/if}
        {#if several}
          <div class="all">
            <label>
              <input
                type="checkbox"
                bind:this={all}
                checked={ticked.length === sheet.changes.length}
                onchange={(event) => store.tick(event.currentTarget.checked ? sheet.changes.map(changeKey) : [])}
              />{fill(app.Sheet_Ticked, ticked.length, sheet.changes.length)}</label
            >
            <button type="button" class="link" aria-expanded={values} onclick={() => (shown = !values)}>{values ? app.Sheet_HideValues : app.Sheet_ShowValues}</button>
          </div>
        {:else if item(only).writes.length > 0}
          {#if !values}<button type="button" class="link" onclick={() => (shown = true)}>{fill(app.Confirm_ShowChanges, item(only).writes.length)}</button>
          {:else}<Values writes={item(only).writes} undo={undoing} {app} />{/if}
        {/if}
      {/if}

      {#if sheet.kind !== 'remove' && (several || sheet.phase !== 'ask')}
        <ul class="rows">
          {#each rows as change (changeKey(change))}
            {const mark = $derived(sheet.phase === 'ask' ? null : markOf(sheet, change, store.state))}
            <li>
              {#if mark}
                <span class="mark {mark}" title={app[markTexts[mark]]}><Icon name={markIcons[mark]} size={20} /><span class="visually-hidden">{app[markTexts[mark]]}</span></span>
              {:else}
                <input
                  type="checkbox"
                  aria-label={name(change)}
                  checked={sheet.ticked.includes(changeKey(change))}
                  onchange={(event) =>
                    store.tick(event.currentTarget.checked ? [...sheet.ticked, changeKey(change)] : sheet.ticked.filter((key) => key !== changeKey(change)))}
                />
              {/if}
              <div class="words">
                <p class="name">
                  {name(change)}
                  {#if item(change).signOut && !undoing}<span class="tag">{demo.signOutTag}</span>{/if}
                </p>
                {#if mark === 'undone'}<p class="notice">{app.Sheet_RowUndone}</p>
                {:else if changeWords(demo, change).notice && !(undoing && mark === 'done')}<p class="notice">{changeWords(demo, change).notice}</p>{/if}
                {#if values && sheet.phase === 'ask'}<Values writes={item(change).writes} undo={undoing} {app} />{/if}
              </div>
              {#if mark === 'done' && sheet.phase === 'done' && !undoing}
                <button type="button" class="btn" aria-label={fill(app.Changes_UndoName, name(change))} onclick={() => {
                    store.undo(change);
                    void tick().then(() => box.querySelector<HTMLElement>('.go')?.focus({ preventScroll: true }));
                  }}>{app.Tweak_Undo}</button>
              {/if}
            </li>
          {/each}
        </ul>
        {#if sheet.phase === 'done' && later.length > 0}<p class="later">{fill(app.Sheet_WaitSignOut, later.join('; '))}</p>{/if}
      {/if}
    </div>

    <footer class={{ idle: sheet.phase === 'running' }}>
      {#if sheet.phase === 'done'}
        {#if !undoing && several && done > 1}
          <button type="button" class="btn" disabled={store.rewinding} onclick={() => void store.rewind([...ticked].reverse().filter((c) => isApplied(store.state, c)))}>{fill(app.Sheet_UndoAll, done)}</button>
        {:else}<span></span>{/if}
        <button type="button" class="btn primary go" data-auto="sheet:close" onclick={() => store.closeSheet()}>{app.Sheet_Close}</button>
      {:else if sheet.phase === 'ask'}
        <span class="safe">{sheet.kind === 'remove' ? app.Debloat_CannotUndo : undoing ? app.Confirm_UndoKeeps : several ? app.Sheet_CanUndo : app.Confirm_Backup}</span>
        <span class="buttons">
          <button type="button" class="btn primary go" data-auto="sheet:go" disabled={ticked.length === 0} onclick={() => void store.goSheet()}>{go}</button>
          <button type="button" class="btn" onclick={() => store.closeSheet()}>{app.Confirm_Cancel}</button>
        </span>
      {/if}
    </footer>
    <!-- Said once the result is there: the heading, then what waits for the next sign-in. -->
    <p class="visually-hidden" role="status">{sheet.phase === 'done' ? [`${title}.`, later.length > 0 ? fill(app.Sheet_WaitSignOut, later.join('; ')) : ''].join(' ').trim() : ''}</p>
  </div>
</div>

<style>
  .smoke {
    position: absolute;
    inset: 0;
    z-index: 5;
    display: grid;
    place-items: center;
    padding: 0 16px 16px;
    background: rgba(0, 0, 0, 0.3);
  }

  .sheet {
    display: flex;
    flex-direction: column;
    width: min(760px, 100%);
    max-height: 100%;
    min-height: 0;
    overflow: hidden;
    border: 1px solid var(--stroke-strong);
    border-radius: var(--radius);
    background: var(--surface);
    box-shadow: var(--shadow-window);
    outline: none;
  }

  .sheet.small {
    width: min(520px, 100%);
  }

  .main {
    flex: 1;
    min-height: 0;
    overflow: auto;
    padding: 24px;
  }

  h2 {
    margin: 0;
    font-family: var(--font-display);
    font-size: 20px;
    font-weight: 600;
  }

  p {
    margin: 0;
  }

  .text {
    margin-top: 4px;
    color: var(--ink-2);
  }

  .small .text {
    margin-top: 12px;
  }

  .tags {
    margin-top: 8px;
  }

  .tag {
    display: inline-block;
    padding: 1px 6px;
    border: 1px solid var(--stroke);
    border-radius: var(--radius-sm);
    background: var(--surface-2);
    font-size: 12px;
  }

  .looks {
    display: flex;
    gap: 8px;
    margin-top: 12px;
  }

  .looks :global(.icon) {
    flex: none;
    color: var(--accent);
  }

  .note {
    display: flex;
    gap: 12px;
    margin-top: 12px;
    padding: 12px 16px;
    border: 1px solid var(--stroke);
    border-radius: var(--radius-sm);
    background: var(--surface-2);
  }

  .note :global(.icon) {
    flex: none;
    margin-top: 2px;
    color: var(--accent);
  }

  .all {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 16px;
    margin: 16px 0 8px;
    padding-left: 12px;
  }

  .all label {
    display: flex;
    align-items: center;
    gap: 12px;
  }

  input {
    flex: none;
    width: 20px;
    height: 20px;
    margin: 0;
    accent-color: var(--accent);
  }

  .link {
    padding: 0;
    border: none;
    background: none;
    color: var(--accent);
    font: inherit;
    text-align: left;
  }

  .main > .link {
    margin-top: 12px;
  }

  .link:hover {
    text-decoration: underline;
    text-underline-offset: 2px;
  }

  .rows {
    display: grid;
    gap: 4px;
    margin: 12px 0 0;
    padding: 0;
    list-style: none;
  }

  .all + .rows {
    margin-top: 0;
  }

  .rows li {
    display: flex;
    align-items: flex-start;
    gap: 12px;
    padding: 8px 12px;
    border: 1px solid var(--stroke);
    border-radius: var(--radius-sm);
    background: var(--surface-2);
  }

  .words {
    flex: 1;
    min-width: 0;
  }

  .notice {
    color: var(--ink-2);
    font-size: 12px;
  }

  .rows .btn {
    align-self: center;
  }

  .mark {
    display: grid;
    flex: none;
    color: var(--ink-3);
  }

  .mark.done {
    color: var(--ok);
  }

  .mark.running {
    color: var(--accent);
    animation: turn 900ms linear infinite;
  }

  @keyframes turn {
    to {
      transform: rotate(360deg);
    }
  }

  .progress {
    height: 3px;
    margin-top: 16px;
    border-radius: 2px;
    background: var(--stroke-strong);
    overflow: hidden;
  }

  .progress span {
    display: block;
    height: 100%;
    background: var(--accent);
    transition: width 160ms linear;
  }

  .count {
    margin-top: 4px;
    color: var(--ink-2);
    font-size: 12px;
    text-align: right;
  }

  .result {
    display: flex;
    align-items: center;
    gap: 16px;
  }

  .result .text {
    margin-top: 0;
  }

  .seal {
    display: grid;
    place-items: center;
    flex: none;
    width: 48px;
    height: 48px;
    border-radius: 12px;
    background: color-mix(in srgb, var(--ok) 16%, transparent);
    color: var(--ok);
  }

  .seal.quiet {
    background: var(--stroke);
    color: var(--ink-2);
  }

  .later {
    margin-top: 12px;
    color: var(--ink-2);
    font-size: 13px;
  }

  footer {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 12px 24px;
    flex: none;
    min-height: 80px;
    padding: 16px 24px;
    border-top: 1px solid var(--stroke);
    background: var(--bg);
  }

  /* While the changes run there is no button: only the place stays, so the window keeps its height. */
  .idle {
    border-color: transparent;
    background: none;
  }

  .safe {
    color: var(--ink-2);
    font-size: 12px;
  }

  .buttons {
    display: flex;
    gap: 8px;
    flex: none;
  }

  footer .btn {
    justify-content: center;
    min-width: 96px;
  }

  .primary.go {
    min-width: 120px;
  }

  :global([data-motion='reduce']) .mark.running,
  :global([data-motion='reduce']) .progress span {
    animation: none;
    transition: none;
  }

  @media (max-width: 899px) {
    .smoke {
      padding: 0 8px 8px;
    }

    .main {
      padding: 16px;
    }

    footer {
      flex-wrap: wrap;
      padding: 12px 16px;
    }

    .buttons {
      flex: 1 1 auto;
      justify-content: flex-end;
    }
  }
</style>
