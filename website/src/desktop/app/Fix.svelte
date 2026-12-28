<script lang="ts">
  // Fix a problem: what people notice, and per symptom what the scan already found here and where the app looks first,
  // each with its explanation page. The repairs themselves need a real PC.
  import type { DesktopStrings } from '../../i18n/desktop-en.ts';
  import { nameOf } from '../../lib/demo-state.ts';
  import { useStore } from '../store.svelte.ts';
  import Icon from '../Icon.svelte';
  import AlsoHere from './AlsoHere.svelte';
  import { handOff } from './focus.ts';
  import { symptomIcons } from './symptoms.ts';
  import { fill, type AppStrings, type Page } from './appKeys.ts';

  let { app, copy, go }: { app: AppStrings; copy: DesktopStrings['app']; go: (page: Page) => void } = $props();
  const store = useStore();
  const demo = store.demo;
  const symptom = $derived(demo.symptoms.find((s) => s.id === store.symptom));
  /** What the scan found for it and is still so. */
  const found = $derived(
    demo.findings.filter((f) => {
      if (!symptom?.found.includes(f.id)) return false;
      if (f.fix === 'startup') return demo.startup.filter((s) => !store.applied({ kind: 'startup', id: s.id })).length > demo.startupThreshold;
      return !store.applied(f.tweak ? { kind: 'tweak', id: f.tweak } : { kind: 'finding', id: f.id });
    }),
  );
  let title: HTMLElement;

  function show(id: string | null, event: Event) {
    void handOff(event.currentTarget, () => title);
    store.symptom = id;
    document.querySelector('[data-window="tunero"] .content')?.scrollTo({ top: 0 });
  }
</script>

<h1 bind:this={title} tabindex="-1">{app.Place_Fix}</h1>
{#if symptom}
  <p class="back"><button type="button" class="btn" onclick={(event) => show(null, event)}><Icon name="chevronRight" size={16} />{app.Symptom_Back}</button></p>
  <section class="card hero">
    <span class="square"><Icon name={symptomIcons[symptom.id]} size={24} /></span>
    <div>
      <h2>{symptom.title}</h2>
      <p>{symptom.sentence}</p>
      {#if found.length === 0}<p>{app.Symptom_NoResults}</p>{/if}
      <p>{found.length === 0 ? app.Symptom_Honest : app.Symptom_HonestFound}</p>
    </div>
  </section>

  {#if found.length > 0}
    <h3>{app.Symptom_Found}</h3>
    <p class="caption">{app.Symptom_FoundHint}</p>
    <ul>
      {#each found as finding (finding.id)}
        <li>
          <span class="text"><strong>{nameOf(finding, store.view)}</strong><span>{store.view === 'full' ? finding.summary : finding.notice}</span></span>
          <button type="button" class="btn" aria-label="{app.Symptom_Open}: {nameOf(finding, store.view)}" onclick={() => go(finding.fix === 'startup' ? 'startup' : 'overview')}>{app.Symptom_Open}</button>
        </li>
      {/each}
    </ul>
  {/if}

  <h3>{copy.symptomChecks}</h3>
  <p class="caption">{copy.symptomChecksHint}</p>
  <ul>
    {#each symptom.steps as step (step.id)}
      <li><a href={step.page} target="_blank" rel="noopener">{step.title}<Icon name="open" size={16} /></a></li>
    {/each}
  </ul>
{:else}
  <p class="sub">{app.Section_SymptomsHint}</p>
  <h2 class="section">{app.Section_Symptoms}</h2>
  <div class="tiles">
    {#each demo.symptoms as tile (tile.id)}
      <button type="button" onclick={(event) => show(tile.id, event)}>
        <Icon name={symptomIcons[tile.id]} size={24} />
        <span class="text"><strong>{tile.title}</strong><span>{tile.examples}</span></span>
      </button>
    {/each}
  </div>
  <p class="caption more">{fill(copy.symptomCount, demo.symptoms.length, demo.symptomCount)}</p>
{/if}
<AlsoHere page="fix" {app} {copy} />

<style>
  .back {
    margin: 8px 0 12px;
  }

  .back :global(.icon) {
    transform: rotate(180deg);
  }

  .hero {
    display: flex;
    gap: 16px;
  }

  .square {
    display: grid;
    place-items: center;
    flex: none;
    width: 48px;
    height: 48px;
    border-radius: 12px;
    background: color-mix(in srgb, var(--accent) 16%, transparent);
    color: var(--accent);
  }

  h2 {
    margin: 0;
    font-family: var(--font-display);
    font-size: 20px;
    font-weight: 600;
  }

  .hero p {
    margin: 4px 0 0;
    color: var(--ink-2);
  }

  h3,
  .section {
    margin: 24px 0 0;
    font-family: inherit;
    font-size: 16px;
    font-weight: 600;
  }

  .section {
    margin: 16px 0 8px;
  }

  .caption {
    margin: 2px 0 8px;
    color: var(--ink-2);
    font-size: 12px;
  }

  .more {
    margin-top: 12px;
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
    align-items: center;
    gap: 16px;
    padding: 10px 16px;
  }

  li + li {
    border-top: 1px solid var(--stroke);
  }

  li a {
    display: flex;
    flex: 1;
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

  .tiles {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(240px, 1fr));
    gap: 8px;
  }

  .tiles button {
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

  .tiles button:hover {
    background: var(--stroke);
  }

  .tiles :global(.icon) {
    flex: none;
    color: var(--accent);
  }
</style>
