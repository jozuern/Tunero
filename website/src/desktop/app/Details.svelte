<script lang="ts">
  // What the app says about one change or step before anyone makes it: its impact, exactly what it writes, and the sources
  // of its explanation page.
  import type { DesktopStrings } from '../../i18n/desktop-en.ts';
  import type { DemoFinding, DemoItem } from '../../lib/demo.ts';
  import { useStore } from '../store.svelte.ts';
  import Icon from '../Icon.svelte';
  import Rating from './Rating.svelte';
  import Writes from './Writes.svelte';
  import { fill, type AppStrings } from './appKeys.ts';

  /** `rated`: the row above has the mark for the impact already. */
  let { item, app, copy, rated = false }: { item: DemoItem | DemoFinding; app: AppStrings; copy: DesktopStrings['app']; rated?: boolean } = $props();
  const store = useStore();
  const effort = $derived('effort' in item ? item.effort : undefined);
  const words = $derived(item.change ?? item);
  const basisLabel = (basis: string) => fill(copy.basisLabel, copy.basis[basis as keyof typeof copy.basis] ?? basis);
</script>

<p class="summary">{item.summary}</p>
{#if effort}<p class="effort"><Icon name="wrench" size={16} />{effort}</p>{/if}
{#if item.impact <= 0}
  <p class="meta"><span>{copy.noFpsEffect}</span></p>
{:else if !rated || item.basis}
  <p class="meta">
    {#if !rated}<Rating value={item.impact} basis={item.basis} {app} />{/if}
    {#if item.basis}<span>{basisLabel(item.basis)}</span>{/if}
  </p>
{/if}
{#if item.ratingReason}<p class="reason">{item.ratingReason}</p>{/if}
{#if item.writes.length > 0}
  <h3>{copy.whatChanges}</h3>
  <Writes writes={item.writes} {copy} ondive={(write) => (store.dive = { title: words.title, write })} />
{/if}
{#if item.alreadySet}<p class="reason">{app.Tweak_AlreadyOnTipIsDefault}</p>{/if}
<h3>{copy.sources}</h3>
<ul class="sources">
  {#each item.sources as source (source)}
    <li><a href={source} target="_blank" rel="noopener" title={source}>{source.replace(/^https?:\/\/(www\.)?/, '')}</a></li>
  {/each}
</ul>
<a class="page" href={item.page} target="_blank" rel="noopener"><Icon name="open" size={16} />{copy.page}</a>

<style>
  p {
    margin: 0 0 12px;
  }

  .summary,
  .reason {
    color: var(--ink-2);
    font-size: 13px;
  }

  .reason {
    margin-top: 8px;
  }

  .effort {
    display: flex;
    gap: 8px;
  }

  .effort :global(.icon) {
    margin-top: 2px;
    color: var(--ink-2);
  }

  .meta {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 4px 12px;
    color: var(--ink-2);
    font-size: 12px;
  }

  h3 {
    margin: 16px 0 0;
    font-size: 14px;
    font-weight: 600;
  }

  /* The sources as the explanation page lists them: one line each, the address cut short where it is long. */
  .sources {
    display: grid;
    grid-template-columns: minmax(0, 1fr);
    gap: 4px;
    margin: 8px 0 0;
    padding: 0;
    list-style: none;
    font-size: 12px;
  }

  .sources a {
    display: block;
    overflow: hidden;
    color: var(--accent);
    text-overflow: ellipsis;
    white-space: nowrap;
  }

  .page {
    display: inline-flex;
    align-items: center;
    gap: 6px;
    margin-top: 12px;
    color: var(--accent);
    font-size: 12px;
  }
</style>
