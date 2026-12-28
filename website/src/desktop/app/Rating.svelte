<script lang="ts">
  // The app's mark for the impact on games (Views/RatingMark.cs): five bars filled up to it and a word, since nobody knows
  // what "2" means on its own. A 0 shows nothing but keeps its place, so the marks of a list stand in one column.
  import { fill, type AppStrings } from './appKeys.ts';

  let { value, basis = '', app }: { value: number; basis?: string; app: AppStrings } = $props();
  const disputed = $derived(basis === 'disputed');
  const words = $derived([app.Impact_Small, app.Impact_Noticeable, app.Impact_Considerable, app.Impact_Large, app.Impact_VeryLarge]);
  const word = $derived(disputed ? app.Impact_Disputed : words[Math.min(Math.max(value, 1), 5) - 1]);
  const label = $derived(fill(app.Impact_Words, word, value));
</script>

<!-- An image to screen readers, named with word and number ("Impact: Large (4 of 5)"); a 0 says nothing. -->
<span class={['rating', { none: value <= 0, disputed }]} title={value > 0 ? label : undefined} role={value > 0 ? 'img' : undefined} aria-label={value > 0 ? label : undefined} aria-hidden={value > 0 ? undefined : 'true'}>
  <span class="bars" aria-hidden="true">
    {#each [1, 2, 3, 4, 5] as bar (bar)}<span class={{ on: bar <= value }}></span>{/each}
  </span>
  <span class="word" aria-hidden="true">{word}</span>
</span>

<style>
  .rating {
    display: inline-flex;
    align-items: center;
    gap: 8px;
    flex: none;
    width: 108px;
  }

  .none {
    visibility: hidden;
  }

  .bars {
    display: flex;
    gap: 3px;
  }

  .bars span {
    width: 5px;
    height: 12px;
    border-radius: 1.5px;
    background: var(--stroke-strong);
  }

  .bars .on {
    background: var(--accent);
  }

  .disputed .on {
    opacity: 0.45;
  }

  .word {
    color: var(--ink-2);
    font-size: 12px;
  }
</style>
