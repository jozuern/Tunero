<script lang="ts">
  // A place of the app the demo has no PC for (its files, its games, its hardware): what the app has there, in the app's
  // own words, and where to read or see more.
  import type { DesktopStrings } from '../../i18n/desktop-en.ts';
  import { useStore } from '../store.svelte.ts';
  import Icon from '../Icon.svelte';
  import AlsoHere from './AlsoHere.svelte';
  import { placeOf } from './places.ts';
  import type { AppStrings, Page } from './appKeys.ts';

  let { page, app, copy }: { page: Page; app: AppStrings; copy: DesktopStrings['app'] } = $props();
  const store = useStore();
  const place = $derived(placeOf(page));
  const sections = $derived(place.sections.filter((s) => !s.full || store.view === 'full'));
  /** Explanation pages that belong here: the first steps the app takes for the symptom of the same subject. */
  const reads = $derived(store.demo.symptoms.find((s) => s.id === ({ space: 'driveFull', games: 'gamesStutter' } as Partial<Record<Page, string>>)[page])?.steps ?? []);
</script>

<h1 tabindex="-1">{app[place.label]}</h1>
<p class="sub">{page === 'settings' ? copy.places.settings : copy.places.note}</p>

<ul>
  {#each sections as section (section.title)}
    <li><strong>{app[section.title]}</strong>{#if section.hint}<span>{app[section.hint]}</span>{/if}</li>
  {/each}
</ul>

{#if reads.length > 0}
  <h2>{copy.places.read}</h2>
  <ul class="links">
    {#each reads as step (step.id)}
      <li><a href={step.page} target="_blank" rel="noopener">{step.title}<Icon name="open" size={16} /></a></li>
    {/each}
  </ul>
{/if}
{#if page === 'settings'}
  <p class="act"><button type="button" class="btn" onclick={() => store.open('settings')}><Icon name="gear" size={16} />{copy.places.openSettings}</button></p>
{:else if page === 'thisPc'}
  <p class="act"><button type="button" class="btn" onclick={() => store.open('screens')}><Icon name="image" size={16} />{copy.places.pictures}</button></p>
{/if}
{#if store.view === 'simple' && place.sections.some((s) => s.full)}<AlsoHere {page} {app} {copy} listed />{/if}

<style>
  h1 {
    outline: none;
  }

  h2 {
    margin: 24px 0 8px;
    font-size: 16px;
    font-weight: 600;
  }

  ul {
    margin: 0;
    padding: 0;
    border: 1px solid var(--stroke);
    border-radius: var(--radius);
    background: var(--surface-2);
    list-style: none;
  }

  li {
    display: flex;
    flex-direction: column;
    gap: 2px;
    padding: 12px 16px;
  }

  li + li {
    border-top: 1px solid var(--stroke);
  }

  li span {
    color: var(--ink-2);
    font-size: 13px;
  }

  li a {
    display: flex;
    align-items: center;
    justify-content: space-between;
    gap: 16px;
    color: var(--ink);
    text-decoration: none;
  }

  li a:hover {
    text-decoration: underline;
    text-underline-offset: 2px;
  }

  li a :global(.icon) {
    flex: none;
    color: var(--ink-2);
  }

  .act {
    margin: 16px 0 0;
  }
</style>
