<script lang="ts">
  // The simple view of Windows tweaks (Views/TweakSetsView.xaml): four sets of the catalog (tweak-sets.json) to choose
  // from, the open one with a switch per setting in everyday words and one button for all of them.
  import { fromAction } from 'svelte/attachments';
  import { untrack } from 'svelte';
  import { slide } from 'svelte/transition';
  import { cubicOut } from 'svelte/easing';
  import type { DesktopStrings } from '../../i18n/desktop-en.ts';
  import type { DemoItem } from '../../lib/demo.ts';
  import { useStore } from '../store.svelte.ts';
  import { animated } from '../motion.ts';
  import Icon from '../Icon.svelte';
  import type { IconName } from '../icons.ts';
  import Toggle from './Toggle.svelte';
  import Details from './Details.svelte';
  import AlsoHere from './AlsoHere.svelte';
  import { flash } from './flash.ts';
  import { placeOf } from './places.ts';
  import { fill, type AppStrings } from './appKeys.ts';

  let { app, copy, tweakCount, selected = $bindable() }: { app: AppStrings; copy: DesktopStrings['app']; tweakCount: number; selected: string | null } = $props();
  const store = useStore();
  const demo = store.demo;
  const icons: Record<string, IconName> = { games: 'gamesBig', ads: 'speakerOff', privacy: 'eyeOff', calm: 'moon' };

  const tweak = (id: string) => demo.tweaks.find((t) => t.id === id)!;
  const applied = (item: DemoItem) => store.applied({ kind: 'tweak', id: item.id });
  const on = (item: DemoItem) => item.alreadySet || applied(item);
  const setOf = (id: string | null) => demo.sets.find((s) => id !== null && (s.tweaks.includes(id) || s.more.includes(id)));

  let openId = $state(untrack(() => setOf(selected)?.id ?? demo.sets[0].id));
  $effect(() => {
    // A tweak shown from elsewhere (the ad in the Explorer) opens its set.
    const set = setOf(selected);
    if (set) untrack(() => (openId = set.id));
  });
  const open = $derived(demo.sets.find((s) => s.id === openId)!);
  const left = $derived(open.tweaks.map(tweak).filter((item) => !on(item)));
  /** Changed by Tunero, but in none of the sets: the fix of a problem. */
  const others = $derived(demo.tweaks.filter((item) => applied(item) && !setOf(item.id)));

  function choose(id: string) {
    openId = id;
    selected = null;
  }

  const applyAll = () =>
    store.ask({ kind: 'apply', changes: left.map((item) => ({ kind: 'tweak' as const, id: item.id })), title: open.title, text: app.TweakSet_ApplyIntro }, () =>
      document.querySelector<HTMLElement>('.tweak input'),
    );
  const flip = (item: DemoItem, value: boolean) => store.ask({ kind: value ? 'apply' : 'undo', changes: [{ kind: 'tweak', id: item.id }] });

  const unfold = (node: Element) => slide(node, { duration: animated(240), easing: cubicOut });
</script>

{#snippet rows(items: DemoItem[])}
  <ul class="rows">
    {#each items as item (item.id)}
      <li class={['tweak', { selected: selected === item.id }]} {@attach fromAction(flash, () => ({ value: on(item) }))}>
        <div class="row">
          <button type="button" class="pick" aria-expanded={selected === item.id} onclick={() => (selected = selected === item.id ? null : item.id)}>
            <strong>{item.plain}</strong>
            <span>{item.notice}</span>
            {#if item.signOut && !on(item)}<span class="later">{app.Badge_TipSignOut}</span>{/if}
          </button>
          {#if item.alreadySet}<span class="set" title={app.Tweak_AlreadyOnTipIsDefault}>{app.Tweak_AlreadyOnShort}</span>
          {:else}<Toggle checked={applied(item)} label={item.plain} auto="tweak:{item.id}" on={app.Tweak_SwitchOn} off={app.Tweak_SwitchOff} onchange={(value) => flip(item, value)} />{/if}
          <span class={['chevron', { turned: selected === item.id }]} aria-hidden="true"><Icon name="chevronRight" size={16} /></span>
        </div>
        {#if selected === item.id}<div class="inline" transition:unfold><Details {item} {app} {copy} /></div>{/if}
      </li>
    {/each}
  </ul>
{/snippet}

<h1 tabindex="-1">{app.Nav_Tweaks}</h1>
<p class="sub">{app.Tweaks_SetsHint}</p>

<div class="frame">
  <div class="sets" role="group" aria-label={app.TweakSet_Label}>
    {#each demo.sets as set (set.id)}
      <button type="button" class={{ current: set.id === openId }} aria-pressed={set.id === openId} data-auto="set:{set.id}" onclick={() => choose(set.id)}>
        <Icon name={icons[set.id]} size={24} />
        <span class="what">
          <strong>{set.title}</strong>
          <span>{set.text}</span>
          <span class="fact">{fill(app.TweakSet_On, set.tweaks.filter((id) => on(tweak(id))).length, set.tweaks.length)}</span>
        </span>
      </button>
    {/each}
  </div>
</div>

<section class="open">
  <header>
    <h2>{open.title}</h2>
    {#if left.length > 0}
      <button type="button" class="btn primary" data-auto="all:{open.id}" onclick={applyAll}>{fill(app.TweakSet_ApplyAll, left.length)}</button>
    {:else}<span class="set"><Icon name="check" size={16} />{app.TweakSet_AllOn}</span>{/if}
  </header>
  {@render rows(open.tweaks.map(tweak))}
</section>

{#if open.more.length > 0}
  <h2 class="section">{app.TweakSet_More}</h2>
  <p class="caption">{app.TweakSet_MoreHint}</p>
  <section class="open">{@render rows(open.more.map(tweak))}</section>
{/if}

{#if others.length > 0}
  <h2 class="section">{app.TweakSet_Other}</h2>
  <section class="open">{@render rows(others)}</section>
{/if}

<AlsoHere
  page="tweaks"
  {app}
  {copy}
  more={fill(copy.tweaksInFull, tweakCount, placeOf('tweaks').sections.filter((s) => s.full).map((s) => app[s.title]).join(', '))}
/>

<style>
  .frame {
    container-type: inline-size;
  }

  .sets {
    display: grid;
    gap: 8px;
  }

  /* Two in a row or all four, as in the app: never one left over. */
  @container (min-width: 480px) {
    .sets {
      grid-template-columns: repeat(2, minmax(0, 1fr));
    }
  }

  @container (min-width: 1000px) {
    .sets {
      grid-template-columns: repeat(4, minmax(0, 1fr));
    }
  }

  .sets button {
    display: flex;
    align-items: flex-start;
    gap: 16px;
    padding: 16px;
    border: 1px solid var(--stroke);
    border-radius: var(--radius);
    background: var(--surface-2);
    color: var(--ink);
    font: inherit;
    text-align: left;
  }

  .sets button:hover {
    background: var(--stroke);
  }

  .sets .current {
    border-color: var(--accent);
    box-shadow: inset 0 0 0 1px var(--accent);
  }

  .sets :global(.icon) {
    flex: none;
    color: var(--accent);
  }

  .what {
    display: flex;
    flex-direction: column;
    gap: 2px;
    color: var(--ink-2);
    font-size: 12px;
  }

  .what strong {
    color: var(--ink);
    font-size: 14px;
    font-weight: 600;
  }

  .fact {
    margin-top: 4px;
    color: var(--accent);
  }

  .open {
    margin-top: 16px;
    border: 1px solid var(--stroke);
    border-radius: var(--radius);
    background: var(--surface-2);
  }

  .open header {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 16px;
    min-height: 56px;
    padding: 12px 16px;
    border-bottom: 1px solid var(--stroke);
  }

  h2 {
    margin: 0;
    font-size: 16px;
    font-weight: 600;
  }

  .section {
    margin: 24px 0 0;
  }

  .section + .open {
    margin-top: 8px;
  }

  .caption {
    margin: 2px 0 8px;
    color: var(--ink-2);
    font-size: 12px;
  }

  .caption + .open {
    margin-top: 0;
  }

  .rows {
    margin: 0;
    padding: 0;
    list-style: none;
  }

  .tweak {
    position: relative;
  }

  .tweak + .tweak {
    border-top: 1px solid var(--stroke);
  }

  .row {
    position: relative;
    display: flex;
    align-items: center;
    gap: 16px;
    padding: 10px 16px;
  }

  .pick {
    display: flex;
    flex: 1;
    flex-direction: column;
    gap: 2px;
    min-width: 0;
    padding: 0;
    border: none;
    background: none;
    color: var(--ink);
    font: inherit;
    text-align: left;
  }

  /* The whole row opens its details, except the switch on it. */
  .pick::after {
    content: '';
    position: absolute;
    inset: 0;
  }

  .row :global(.toggle) {
    position: relative;
    z-index: 1;
  }

  .pick strong {
    font-weight: 400;
  }

  .pick span {
    color: var(--ink-2);
    font-size: 12px;
  }

  .set {
    display: inline-flex;
    align-items: center;
    gap: 8px;
    flex: none;
    color: var(--ink-2);
    font-size: 12px;
  }

  .row .set {
    width: 148px;
  }

  .set :global(.icon) {
    color: var(--ok);
  }

  .chevron {
    display: grid;
    flex: none;
    color: var(--ink-2);
  }

  .chevron :global(.icon) {
    transition: transform 160ms;
  }

  .chevron.turned :global(.icon) {
    transform: rotate(90deg);
  }

  .inline {
    margin: 0 16px 16px;
    padding: 12px 16px;
    border: 1px solid var(--stroke);
    border-radius: var(--radius-sm);
    background: var(--surface);
  }

  :global([data-motion='reduce']) .chevron :global(.icon) {
    transition: none;
  }

  @media (max-width: 899px) {
    .row {
      flex-wrap: wrap;
      gap: 8px 16px;
    }

    .pick {
      flex-basis: calc(100% - 32px);
      order: -2;
    }

    .chevron {
      order: -1;
    }

    .open header {
      flex-wrap: wrap;
    }
  }
</style>
