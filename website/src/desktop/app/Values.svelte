<script lang="ts">
  // The exact values of a change as the change window lists them: where, what is there now, what it becomes (or, for an
  // undo, what Tunero set and what was there before).
  import type { Write } from '../../lib/demo.ts';
  import { fill, type AppStrings } from './appKeys.ts';

  let { writes, undo, app }: { writes: Write[]; undo: boolean; app: AppStrings } = $props();
</script>

<ul class="values">
  {#each writes as write (write.where)}
    <li class={{ words: !write.registry }}>
      <span class="where">{write.where}</span>
      <span>{undo ? fill(app.Sheet_ValueSet, write.to) : fill(app.Sheet_ValueNow, write.from)}</span>
      <span class="new">{undo ? fill(app.Sheet_ValueBack, write.from) : fill(app.Sheet_ValueNew, write.to)}</span>
    </li>
  {/each}
</ul>

<style>
  .values {
    display: grid;
    gap: 4px;
    margin: 4px 0;
    padding: 0;
    list-style: none;
  }

  li {
    display: grid;
    grid-template-columns: minmax(0, 1fr) minmax(0, 0.45fr) minmax(0, 0.45fr);
    gap: 0 16px;
    color: var(--ink-2);
    font-family: var(--mono);
    font-size: 12px;
    overflow-wrap: anywhere;
  }

  li.words {
    font-family: var(--font);
  }

  .new {
    color: var(--ink);
  }

  @media (max-width: 599px) {
    li {
      grid-template-columns: minmax(0, 1fr) minmax(0, 1fr);
    }

    .where {
      grid-column: 1 / -1;
    }
  }
</style>
