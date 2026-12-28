<script lang="ts">
  // Apps, the section "Apps from Windows": preinstalled apps from the app's reviewed list, removed one by one or several
  // ticked ones together; what is gone is listed below. The app asks first and says that this cannot be undone here.
  import { fade, slide } from 'svelte/transition';
  import { cubicOut } from 'svelte/easing';
  import type { DesktopStrings } from '../../i18n/desktop-en.ts';
  import type { DemoItem } from '../../lib/demo.ts';
  import { useStore } from '../store.svelte.ts';
  import { animated } from '../motion.ts';
  import Icon from '../Icon.svelte';
  import AlsoHere from './AlsoHere.svelte';
  import { appIcons } from '../startup.ts';
  import { single } from '../clicks.ts';
  import { fill, type AppStrings } from './appKeys.ts';
  import { handOff } from './focus.ts';

  let { app, copy }: { app: AppStrings; copy: DesktopStrings['app'] } = $props();
  const store = useStore();
  const installed = $derived(store.demo.apps.filter((a) => !store.applied({ kind: 'app', id: a.id })));
  const removed = $derived(store.demo.apps.filter((a) => store.applied({ kind: 'app', id: a.id })));

  let picked = $state<string[]>([]);
  const chosen = $derived(installed.filter((a) => picked.includes(a.id)));
  /** What the last removal took, said once it is over. */
  let asked = $state<DemoItem[]>([]);
  const gone = $derived(store.removing ? [] : asked.filter((a) => removed.includes(a)));

  // A removed app folds out of the list, the rows below glide up as it closes, and it unfolds in Removed apps (and the
  // other way when it comes back); at once with animation effects off. No animate:flip: it takes a leaving row out of the
  // layout, so the heading between the lists would jump under it.
  const leave = (node: Element) => slide(node, { duration: animated(320), easing: cubicOut });
  const arrive = (node: Element) => slide(node, { duration: animated(360), delay: animated(120), easing: cubicOut });

  let removedHeading: HTMLElement;
  let list: HTMLElement;

  /** Asks; afterwards the keyboard focus moves to the next app's Remove, or to the heading below after the last. */
  function remove(items: DemoItem[], index = 0) {
    asked = items;
    store.ask({ kind: 'remove', changes: items.map((a) => ({ kind: 'app' as const, id: a.id })) }, () => list);
    next = index;
  }
  let next = 0;
  let wasRemoving = false;
  $effect(() => {
    const now = store.removing !== null;
    if (wasRemoving && !now) {
      picked = picked.filter((id) => installed.some((a) => a.id === id));
      const buttons = [...list.querySelectorAll<HTMLElement>('[data-remove]')].filter((b) => installed.some((a) => a.id === b.dataset.remove));
      const target = buttons[Math.min(next, buttons.length - 1)] ?? removedHeading;
      if (!document.activeElement || document.activeElement === document.body || list.contains(document.activeElement)) target.focus({ preventScroll: true });
    }
    wasRemoving = now;
  });
</script>

<h1 tabindex="-1">{app.Debloat_Title}</h1>
<h2>{app.Section_WindowsApps}</h2>
<p class="sub">{app.Debloat_Hint}</p>

<div class="card warn">
  <Icon name="warning" size={20} />
  <span class="text">{app.Debloat_CannotUndo}</span>
  <span class="count">{fill(app.Debloat_SelectedCount, chosen.length)}</span>
  <button type="button" class="btn primary" data-auto="apps:remove" disabled={chosen.length === 0 || store.removing !== null} onclick={() => remove(chosen)}><Icon name="trash" size={16} />{app.Debloat_RemoveSelected}</button>
</div>

<p class={['run', { empty: !store.removing && gone.length === 0 }]} role="status">
  {#if store.removing}{app.Debloat_Removing}: {fill(app.Work_Count, store.removing.done, store.removing.total)}
  {:else if gone.length === 1}{fill(app.Debloat_Removed, gone[0].title)}
  {:else if gone.length > 1}{fill(app.Debloat_RemovedCount, gone.length)}{/if}
</p>

<ul bind:this={list} tabindex="-1">
  {#each installed as item, index (item.id)}
    <li class="card" in:arrive out:leave>
      <label data-auto="app:{item.id}">
        <input
          type="checkbox"
          aria-label={fill(app.Start_PickName, item.title)}
          checked={picked.includes(item.id)}
          onchange={(event) => (picked = event.currentTarget.checked ? [...picked, item.id] : picked.filter((id) => id !== item.id))}
        />
      </label>
      <Icon name={appIcons[store.demo.apps.indexOf(item)]} size={24} />
      <span class="text"><strong>{item.title}</strong><span>{app.Debloat_RowReinstall}</span></span>
      <button type="button" class="btn" data-remove={item.id} disabled={store.removing !== null} aria-label={fill(app.Debloat_RemoveName, item.title)} onclick={single(() => remove([item], index))}><Icon name="trash" size={16} />{app.Debloat_Remove}</button>
    </li>
  {/each}
</ul>

<h2 class="removed" bind:this={removedHeading} tabindex="-1">{app.Debloat_RemovedTitle}</h2>
{#if removed.length === 0}
  <p class="empty-text" in:fade={{ duration: animated(200) }}>{app.Debloat_RemovedEmpty}</p>
{/if}
<!-- Always there, so the first app removed slides in like the others. -->
<ul>
  {#each removed as item (item.id)}
    <li class="card done" in:arrive out:leave>
      <Icon name="check" size={20} />
      <span class="text"><strong>{item.title}</strong><span>{copy.removed}</span></span>
      <button
        type="button"
        class="btn"
        aria-label="{app.Debloat_Reinstall}: {item.title}"
        title={copy.reinstallHint}
        onclick={single((event) => {
          // The row leaves this list: the focus follows the app to its Remove button in the list above.
          void handOff(event.currentTarget, () => list.querySelector<HTMLElement>(`[data-remove="${item.id}"]`));
          store.undo({ kind: 'app', id: item.id });
        })}>{app.Debloat_Reinstall}</button
      >
    </li>
  {/each}
</ul>
<AlsoHere page="apps" {app} {copy} />

<style>
  h2 {
    margin: 12px 0 2px;
    font-size: 16px;
    font-weight: 600;
  }

  .removed {
    margin: 24px 0 8px;
  }

  ul {
    display: grid;
    gap: 4px;
    margin: 0;
    padding: 0;
    list-style: none;
    outline: none;
  }

  li,
  .warn {
    display: flex;
    align-items: center;
    gap: 16px;
    padding: 10px 16px !important;
  }

  .warn {
    flex-wrap: wrap;
    padding: 12px 16px !important;
  }

  .warn > :global(.icon) {
    flex: none;
    color: #fce100;
  }

  :global([data-theme='light']) .warn > :global(.icon) {
    color: #9d5d00;
  }

  .warn .text {
    flex-basis: 200px;
  }

  .count {
    color: var(--ink-2);
  }

  label {
    display: grid;
    flex: none;
  }

  input {
    width: 20px;
    height: 20px;
    margin: 0;
    accent-color: var(--accent);
  }

  .text {
    display: flex;
    flex: 1;
    flex-direction: column;
    min-width: 0;
  }

  .text strong {
    font-weight: 600;
  }

  .text span {
    color: var(--ink-2);
    font-size: 12px;
  }

  .run {
    margin: 12px 0;
    padding: 10px 16px;
    border-radius: var(--radius);
    background: color-mix(in srgb, var(--ok) 16%, transparent);
  }

  .run.empty {
    margin: 0 0 12px;
    padding: 0;
    background: none;
  }

  .done {
    color: var(--ink-2);
  }

  .done > :global(.icon) {
    color: var(--ok);
  }

  .empty-text {
    margin: 0;
    color: var(--ink-2);
  }

  /* Only the bin is left of the button. The doubled class outweighs the window's own button style. */
  @media (max-width: 599px) {
    li.card .btn.btn {
      width: 40px;
      padding: 0;
      justify-content: center;
      font-size: 0;
      gap: 0;
    }

    li.done .btn.btn {
      width: auto;
      padding: 0 12px;
      font-size: 14px;
    }
  }
</style>
