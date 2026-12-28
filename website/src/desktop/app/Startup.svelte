<script lang="ts">
  // Startup: the programs that start at sign-in, each with the app's switch. The simple view shows them as cards; the full
  // one as a table where several can be ticked and turned off at once.
  import { fromAction } from 'svelte/attachments';
  import type { DesktopStrings } from '../../i18n/desktop-en.ts';
  import { useStore } from '../store.svelte.ts';
  import Icon from '../Icon.svelte';
  import Toggle from './Toggle.svelte';
  import AlsoHere from './AlsoHere.svelte';
  import { flash } from './flash.ts';
  import { startupIcons } from '../startup.ts';
  import { fill, type AppStrings } from './appKeys.ts';

  let { app, copy }: { app: AppStrings; copy: DesktopStrings['app'] } = $props();
  const store = useStore();
  const items = store.demo.startup;
  const full = $derived(store.view === 'full');
  const isOff = (id: string) => store.applied({ kind: 'startup', id });

  /** The ticked programs; only the full view has ticks, as in the app. */
  let picked = $state<string[]>([]);
  const toTurnOff = $derived(picked.filter((id) => !isOff(id)));
  let all: HTMLInputElement | undefined = $state();
  $effect(() => {
    if (all) all.indeterminate = picked.length > 0 && picked.length < items.length;
  });

  const flip = (id: string, value: boolean) => store.ask({ kind: value ? 'undo' : 'apply', changes: [{ kind: 'startup', id }] });
  const turnOff = () => store.ask({ kind: 'apply', changes: toTurnOff.map((id) => ({ kind: 'startup' as const, id })), title: app.Start_OffTitle, text: '' }, () => all);
</script>

<h1 tabindex="-1">{app.Startup_Title}</h1>
<p class="sub">{app.Section_StartProgramsHint}</p>

{#if full}
  <div class="bar">
    <span role="status">{fill(app.Tweaks_Picked, picked.length)}</span>
    <button type="button" class="btn" data-auto="startup:off" disabled={toTurnOff.length === 0} onclick={turnOff}>{app.Start_TurnOff}</button>
  </div>
{/if}

<ul class={{ table: full }}>
  {#if full}
    <li class="heads">
      <label data-auto="startup:all"
        ><input type="checkbox" bind:this={all} aria-label={app.Tweaks_PickAll} checked={picked.length === items.length} onchange={(event) => (picked = event.currentTarget.checked ? items.map((x) => x.id) : [])} /></label
      >
      <span class="name">{app.Start_HeadName}</span>
      <span class="state">{app.Start_HeadOn}</span>
    </li>
  {/if}
  {#each items as item, i (item.id)}
    <li class={{ card: !full }} {@attach fromAction(flash, () => ({ value: isOff(item.id) }))}>
      {#if full}
        <input
          type="checkbox"
          aria-label={fill(app.Start_PickName, item.title)}
          checked={picked.includes(item.id)}
          onchange={(event) => (picked = event.currentTarget.checked ? [...picked, item.id] : picked.filter((id) => id !== item.id))}
        />
      {/if}
      <Icon name={startupIcons[i]} size={full ? 20 : 24} />
      <span class="name"><strong>{item.title}</strong></span>
      <span class="state">
        <Toggle checked={!isOff(item.id)} label={item.title} auto="startup:{item.id}" on={app.Startup_Enabled} off={app.Startup_Disabled} onchange={(value) => flip(item.id, value)} />
      </span>
    </li>
  {/each}
</ul>
<AlsoHere page="startup" {app} {copy} />

<style>
  .bar {
    display: flex;
    align-items: center;
    gap: 16px;
    margin-bottom: 8px;
  }

  ul {
    display: grid;
    gap: 4px;
    margin: 0;
    padding: 0;
    list-style: none;
  }

  li {
    position: relative;
    display: flex;
    align-items: center;
    gap: 16px;
    padding: 12px 16px !important;
  }

  .table {
    gap: 0;
    border: 1px solid var(--stroke);
    border-radius: var(--radius);
    background: var(--surface-2);
  }

  .table li {
    min-height: 40px;
    padding: 6px 16px !important;
  }

  .table li + li {
    border-top: 1px solid var(--stroke);
  }

  .heads {
    color: var(--ink-2);
    font-size: 12px;
  }

  .heads label {
    display: grid;
  }

  .heads .name {
    margin-left: 36px;
  }

  input {
    flex: none;
    width: 20px;
    height: 20px;
    margin: 0;
    accent-color: var(--accent);
  }

  .name {
    display: flex;
    flex: 1;
    flex-direction: column;
    min-width: 0;
  }

  .name strong {
    font-weight: 600;
  }

  .table .name strong {
    font-weight: 400;
  }

  .state {
    flex: none;
    width: 112px;
  }

  .state :global(.toggle .state) {
    min-width: 0;
  }

  @media (max-width: 899px) {
    .state {
      width: 88px;
    }
  }
</style>
