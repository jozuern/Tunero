<script lang="ts">
  // The full view of Windows tweaks (Views/TweakTableView.xaml): exact names in groups, the impact on games, the state,
  // and a pane with everything the selected tweak writes. What can help in games comes first, then the app's categories.
  import type { DesktopStrings } from '../../i18n/desktop-en.ts';
  import type { DemoItem } from '../../lib/demo.ts';
  import { useStore } from '../store.svelte.ts';
  import Icon from '../Icon.svelte';
  import Rating from './Rating.svelte';
  import Toggle from './Toggle.svelte';
  import Details from './Details.svelte';
  import AlsoHere from './AlsoHere.svelte';
  import { flash } from './flash.ts';
  import { handOff } from './focus.ts';
  import { fill, type AppStrings } from './appKeys.ts';

  let { app, copy, tweakCount, selected = $bindable() }: { app: AppStrings; copy: DesktopStrings['app']; tweakCount: number; selected: string | null } = $props();
  const store = useStore();
  const tweaks = store.demo.tweaks;
  const groupOf = (item: DemoItem) => (item.impact > 0 ? app.Tweaks_GroupGames : (item.category ?? ''));
  const groups = [...new Set(tweaks.map(groupOf))].map((name) => ({ name, items: tweaks.filter((t) => groupOf(t) === name) }));

  const item = $derived(tweaks.find((t) => t.id === selected));
  const applied = (x: DemoItem) => store.applied({ kind: 'tweak', id: x.id });
  const on = (x: DemoItem) => x.alreadySet || applied(x);

  function closeDetails(event: Event) {
    // The button goes with the details: the focus returns to the tweak they were about.
    const pick = document.querySelector<HTMLElement>('.tweak.selected .pick');
    void handOff(event.currentTarget, () => pick);
    selected = null;
  }
</script>

{#snippet close()}
  <button type="button" class="close" aria-label={copy.closeDetails} title={copy.closeDetails} onclick={closeDetails}>
    <Icon name="dismiss" size={16} />
  </button>
{/snippet}

<div class="wrap">
  <div class="layout" class:open={item}>
    <div class="list">
      <h1 tabindex="-1">{app.Nav_Tweaks}</h1>
      <p class="sub">{app.Tweaks_Hint} {fill(copy.tweaksHint, tweaks.length, tweakCount)}</p>

      <div class="table">
        <div class="heads" aria-hidden="true"><span>{app.Tweaks_HeadName}</span><span class="impact">{app.Tweaks_HeadImpactGames}</span><span class="state">{app.Tweaks_HeadState}</span></div>
        {#each groups as group (group.name)}
          <section>
            <header><h2>{group.name}</h2><span>{fill(app.Tweaks_GroupCount, group.items.length, group.items.filter(on).length)}</span></header>
            {#each group.items as x (x.id)}
              <div class="tweak" class:selected={selected === x.id} use:flash={{ value: on(x) }}>
                <button type="button" class="pick" aria-pressed={selected === x.id} onclick={() => (selected = x.id)}>{x.title}</button>
                <span class="impact"><Rating value={x.impact} basis={x.basis} {app} /></span>
                <span class="state">
                  {#if x.alreadySet}<span class="set" title={app.Tweak_AlreadyOnTipIsDefault}>{app.Tweak_AlreadyOnShort}</span>
                  {:else}<Toggle checked={applied(x)} label={x.title} on={app.Tweak_SwitchOn} off={app.Tweak_SwitchOff} onchange={(value) => store.ask({ kind: value ? 'apply' : 'undo', changes: [{ kind: 'tweak', id: x.id }] })} />{/if}
                </span>
              </div>
              {#if selected === x.id}
                <div class="inline">
                  {@render close()}
                  <Details item={x} {app} {copy} />
                </div>
              {/if}
            {/each}
          </section>
        {/each}
      </div>
      <AlsoHere page="tweaks" {app} {copy} />
    </div>

    <aside class="pane" aria-live="polite">
      {#if item}
        <header class="pane-head">
          <h2>{item.title}</h2>
          {@render close()}
        </header>
        <Details {item} {app} {copy} />
      {/if}
    </aside>
  </div>
</div>

<style>
  .wrap {
    container-type: inline-size;
  }

  .layout {
    display: grid;
    grid-template-columns: minmax(0, 1fr);
    gap: 24px;
    align-items: start;
  }

  @container (min-width: 780px) {
    .layout.open {
      grid-template-columns: minmax(0, 1fr) 300px;
    }
  }

  .table {
    border: 1px solid var(--stroke);
    border-radius: var(--radius);
    background: var(--surface-2);
  }

  .heads,
  .tweak {
    display: flex;
    align-items: center;
    gap: 16px;
    padding: 0 16px;
  }

  .heads {
    min-height: 32px;
    color: var(--ink-2);
    font-size: 12px;
  }

  .heads span:first-child,
  .pick {
    flex: 1;
    min-width: 0;
  }

  .impact {
    flex: none;
    width: 108px;
  }

  .state {
    flex: none;
    width: 172px;
    white-space: nowrap;
  }

  section header {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 16px;
    min-height: 44px;
    padding: 0 16px;
    border-top: 1px solid var(--stroke);
  }

  h2 {
    margin: 0;
    font-size: 14px;
    font-weight: 600;
  }

  section header span,
  .set {
    color: var(--ink-2);
    font-size: 12px;
  }

  .tweak {
    position: relative;
    min-height: 40px;
    border-top: 1px solid var(--stroke);
  }

  .tweak:hover {
    background: var(--stroke);
  }

  .tweak.selected {
    background: color-mix(in srgb, var(--accent) 14%, transparent);
  }

  .pick {
    padding: 8px 0;
    border: none;
    background: none;
    color: var(--ink);
    font: inherit;
    text-align: left;
  }

  /* The whole row selects its tweak, except the switch on it. */
  .pick::after {
    content: '';
    position: absolute;
    inset: 0;
  }

  .tweak :global(.toggle) {
    position: relative;
    z-index: 1;
  }

  .pane {
    position: sticky;
    top: 0;
    padding: 16px;
    border: 1px solid var(--stroke);
    border-radius: var(--radius);
    background: var(--surface-2);
  }

  .pane-head {
    display: flex;
    align-items: flex-start;
    gap: 8px;
    margin-bottom: 8px;
  }

  .pane-head h2 {
    flex: 1;
    font-size: 18px;
  }

  .close {
    display: grid;
    place-items: center;
    flex: none;
    width: 28px;
    height: 28px;
    margin: -4px -8px 0 auto;
    border: none;
    border-radius: var(--radius-sm);
    background: transparent;
    color: var(--ink-2);
  }

  .close:hover {
    background: var(--stroke);
  }

  /* The details under the selected tweak, when the window is too narrow for the side pane. */
  .inline {
    display: none;
    padding: 12px 16px;
    border-top: 1px solid var(--stroke);
    background: var(--surface);
  }

  .inline .close {
    float: right;
    margin: -4px -8px 0 8px;
  }

  .layout:not(.open) .pane {
    display: none;
  }

  /* With the pane beside it the list keeps name and state, as the app's table drops its columns one by one. */
  @container (min-width: 780px) and (max-width: 960px) {
    .open .impact {
      display: none;
    }
  }

  @container (max-width: 779px) {
    .pane {
      display: none;
    }

    .inline {
      display: block;
    }
  }

  @container (max-width: 560px) {
    .heads .impact,
    .heads .state {
      display: none;
    }

    .tweak {
      flex-wrap: wrap;
      gap: 0 16px;
      padding-bottom: 8px;
    }

    .pick {
      flex-basis: 100%;
    }
  }
</style>
