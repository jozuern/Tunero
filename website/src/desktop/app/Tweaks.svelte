<script lang="ts">
  // Windows tweaks: sets in everyday words in the simple view, the table with exact names and ratings in the full one.
  import type { DesktopStrings } from '../../i18n/desktop-en.ts';
  import { useStore } from '../store.svelte.ts';
  import TweakSets from './TweakSets.svelte';
  import TweakTable from './TweakTable.svelte';
  import type { AppStrings } from './appKeys.ts';

  let { app, copy, tweakCount }: { app: AppStrings; copy: DesktopStrings['app']; tweakCount: number } = $props();
  const store = useStore();

  /** The tweak whose details are open. */
  let selected = $state<string | null>(store.showTweak);
  $effect(() => {
    if (!store.showTweak) return;
    selected = store.showTweak;
    store.showTweak = null;
    // Bring it into view once the page has laid out, scrolling only the page (scrollIntoView would also scroll the
    // window frame, which clips its overflow).
    requestAnimationFrame(() => {
      const row = document.querySelector('.tweak.selected');
      const page = row?.closest('.content');
      if (!row || !page) return;
      page.scrollTop += row.getBoundingClientRect().top - page.getBoundingClientRect().top - page.clientHeight / 3;
    });
  });
</script>

{#if store.view === 'full'}
  <TweakTable {app} {copy} {tweakCount} bind:selected />
{:else}
  <TweakSets {app} {copy} {tweakCount} bind:selected />
{/if}
