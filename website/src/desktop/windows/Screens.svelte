<script lang="ts">
  // Pictures of the real app, as the Photos app shows them: the demo beside them is a stand-in, these are not.
  import type { DesktopStrings } from '../../i18n/desktop-en.ts';
  import type { Screen } from '../Desktop.svelte';
  import { fill } from '../app/appKeys.ts';

  let { copy, screens }: { copy: DesktopStrings['screens']; screens: Screen[] } = $props();
  let selected = $state(0);
  const screen = $derived(screens[selected]);
</script>

<div class="photos">
  <figure>
    {#key screen.id}
      <img src={screen.src} srcset={screen.srcset} sizes="min(1000px, 100vw)" width={screen.width} height={screen.height} alt={fill(copy.alt, copy.pages[screen.id])} />
    {/key}
    <figcaption>
      <span>{copy.captions[screen.id]}</span>
      <span class="note">{copy.note} <a href={screen.full} target="_blank" rel="noopener">{copy.full}</a></span>
    </figcaption>
  </figure>
  <div class="strip" role="group" aria-label={copy.label}>
    {#each screens as item, i (item.id)}
      <button type="button" aria-pressed={i === selected} class={{ current: i === selected }} onclick={() => (selected = i)}>{copy.pages[item.id]}</button>
    {/each}
  </div>
</div>

<style>
  .photos {
    display: flex;
    flex-direction: column;
    flex: 1;
    min-height: 0;
    background: var(--surface);
  }

  figure {
    display: flex;
    flex-direction: column;
    flex: 1;
    min-height: 0;
    margin: 0;
  }

  /* The whole picture, as large as the window lets it be. */
  img {
    flex: 1;
    width: 100%;
    min-height: 0;
    object-fit: contain;
    background: var(--bg);
  }

  figcaption {
    display: grid;
    gap: 2px;
    padding: 8px 16px;
    font-size: 14px;
    user-select: text;
  }

  .note {
    color: var(--ink-2);
    font-size: 12px;
  }

  a {
    color: var(--accent);
  }

  .strip {
    display: flex;
    flex-wrap: wrap;
    justify-content: center;
    gap: 4px;
    padding: 8px 16px;
    border-top: 1px solid var(--stroke);
  }

  button {
    min-height: 32px;
    padding: 4px 12px;
    border: 1px solid transparent;
    border-radius: var(--radius-sm);
    background: transparent;
    color: var(--ink);
    font: inherit;
    font-size: 14px;
  }

  button:hover {
    background: var(--stroke);
  }

  .current {
    border-color: var(--stroke-strong);
    background: var(--surface-2);
    font-weight: 600;
  }
</style>
