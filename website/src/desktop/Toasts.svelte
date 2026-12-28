<script lang="ts">
  // Notifications of the demo PC. Each comes from something Tunero can turn off (a tweak or a startup program), so
  // it stops the moment that change is applied and comes back with Undo.
  import { untrack } from 'svelte';
  import { chime } from './sound.ts';
  import { fly } from 'svelte/transition';
  import { flip } from 'svelte/animate';
  import type { DesktopStrings } from '../i18n/desktop-en.ts';
  import { useStore } from './store.svelte.ts';
  import { animated } from './motion.ts';
  import { toastSources, type ToastKey as Key } from './toasts.ts';
  import Icon from './Icon.svelte';
  import DownloadNote from './DownloadNote.svelte';

  let {
    copy,
    running,
    still = false,
    download,
  }: {
    copy: DesktopStrings;
    running: boolean;
    /** The comparison: the first live ones that fit, three at most, standing still. */
    still?: boolean;
    /** For the note after a click on Install: the exe, its version, and where the classic page says what to do when Windows warns. */
    download?: { url: string; version: string; help: string };
  } = $props();
  const store = useStore();

  const sources = toastSources(store);

  let shown = $state<Key[]>([]);
  /** How many the comparison's pile holds: three, or fewer on a screen too short for them. */
  let stillCount = $state(3);
  const visible = $derived(still ? sources.filter((s) => s.live()).slice(0, stillCount).map((s) => s.key) : shown.filter((key) => sources.find((s) => s.key === key)!.live()));
  const quietUntil = new Map<Key, number>();
  let next = 0;

  let list: HTMLElement | undefined = $state();
  /** Counts the browser window's resizes: what fits is measured again. */
  let resized = $state(0);
  const gap = 8;
  /** The height of a notification not drawn yet: the tallest seen so far, at first one with two lines of text. */
  let tallest = 116;

  /**
   * The room for the pile: from the "This PC" widget down to the pile's foot above the taskbar, less the note after
   * Install, which stands below the notifications.
   */
  function space(): number {
    if (!list) return 0;
    const widget = document.querySelector('.widget')?.getBoundingClientRect();
    const note = list.querySelector<HTMLElement>('.note');
    return list.getBoundingClientRect().bottom - (widget && widget.height > 0 ? widget.bottom + 12 : 12) - (note ? note.offsetHeight + gap : 0);
  }

  /**
   * How many notifications may stand at once, `most` at best: as many as fit below the widget, and one where more
   * would cover a window's buttons or stand on the note after Install. Where not even one fits (a short window, or a
   * font that runs to more lines), none.
   */
  function room(most: number): number {
    const windowOpen = Object.values(store.windows).some((w) => w.open && !w.minimized);
    const big = innerWidth >= 1500 && innerHeight >= 960;
    if (store.downloadNote || (windowOpen && !big)) most = 1;
    return Math.max(0, Math.min(most, Math.floor((space() + gap) / (tallest + gap))));
  }

  /** Shows the next live toast; `stack` is how many may stand at once where they fit. */
  function showNext(stack = innerWidth >= 1500 && innerHeight >= 960 ? 2 : 1) {
    if (!running || document.hidden) return;
    const limit = room(stack);
    if (limit === 0) return;
    for (let i = 0; i < sources.length; i++) {
      const source = sources[(next + i) % sources.length];
      if (!source.live() || shown.includes(source.key) || (quietUntil.get(source.key) ?? 0) > Date.now()) continue;
      next = (sources.indexOf(source) + 1) % sources.length;
      shown = [...(limit > 1 ? shown.slice(-(limit - 1)) : []), source.key];
      chime();
      setTimeout(() => hide(source.key, 12000), 7000);
      return;
    }
  }

  /**
   * Hides a toast and keeps it away for `quiet` ms. The auto-hide timer of a toast the visitor already dismissed finds it
   * gone and does nothing, so it cannot cut the longer quiet of the dismissal short.
   */
  function hide(key: Key, quiet: number) {
    if (!shown.includes(key)) return;
    shown = shown.filter((k) => k !== key);
    quietUntil.set(key, Math.max(quietUntil.get(key) ?? 0, Date.now() + quiet));
  }

  // A window opened, the note after Install came or the browser window changed its size: the pile shrinks to what may
  // stand now, the newest ones.
  $effect(() => {
    void store.downloadNote;
    void Object.values(store.windows).some((w) => w.open && !w.minimized);
    void resized;
    untrack(() => {
      const limit = room(3);
      if (shown.length > limit) shown = shown.slice(shown.length - limit);
    });
  });

  // Once the pile is drawn its real heights are known: while it reaches the widget (a notification with more lines than
  // the others), its oldest one goes, the last one too. The comparison's pile holds one fewer instead. The tallest
  // height seen stays, so one that did not fit does not come back.
  $effect(() => {
    const keys = visible;
    void store.downloadNote;
    void resized;
    if (!list) return;
    const sizes = keys.map((key) => list!.querySelector<HTMLElement>(`[data-toast="${key}"]`)?.offsetHeight ?? tallest);
    tallest = Math.max(tallest, ...sizes);
    const pile = sizes.reduce((sum, size) => sum + size, 0) + gap * Math.max(0, sizes.length - 1);
    if (sizes.length > 0 && pile > space()) untrack(() => (still ? (stillCount = sizes.length - 1) : (shown = shown.slice(1))));
  });

  function onResize() {
    stillCount = 3;
    resized += 1;
  }

  // The arrival: on an untouched demo PC the nags pile up at once, three in a row, then come one at a time.
  $effect(() => {
    if (!running || still) return;
    return untrack(() => {
      const untouched = store.state.applied.length === 0;
      const timers = untouched ? [700, 1150, 1600].map((at) => setTimeout(() => showNext(3), at)) : [setTimeout(() => showNext(), 1200)];
      const interval = setInterval(() => showNext(), 4500);
      return () => {
        timers.forEach(clearTimeout);
        clearInterval(interval);
      };
    });
  });

  const motion = (node: Element) => fly(node, { x: animated(360), duration: animated(260), opacity: 0 });
</script>

<svelte:window onresize={onResize} />

<!-- Not a live region: the demo's nags would be read out every few seconds. -->
<div class="toasts" data-anchor="toasts" bind:this={list}>
  {#each visible as key (key)}
    {const toast = $derived(copy.toasts[key])}
    {const source = $derived(sources.find((s) => s.key === key)!)}
    <div class="toast" data-toast={key} {...source.mark} in:motion out:motion animate:flip={{ duration: animated(220) }}>
      <div class="head">
        <Icon name={source.icon} size={16} />
        <span>{toast.app}</span>
        <button type="button" aria-label="{copy.dismiss}: {toast.app}" title={copy.dismiss} onclick={() => hide(key, 30000)}>
          <Icon name="dismiss" size={16} />
        </button>
      </div>
      <strong>{toast.title}</strong>
      <p>{toast.body}</p>
    </div>
  {/each}
  {#if download && store.downloadNote}
    <DownloadNote {copy} download={download.url} version={download.version} href={download.help} />
  {/if}
</div>

<style>
  .toasts {
    position: fixed;
    right: 12px;
    bottom: 60px;
    z-index: 8000;
    display: flex;
    flex-direction: column;
    gap: 8px;
    width: min(364px, calc(100vw - 24px));
    pointer-events: none;
  }

  .toast {
    pointer-events: auto;
    padding: 12px 16px 16px;
    border: 1px solid var(--stroke-strong);
    border-radius: var(--radius);
    background: var(--acrylic-strong);
    -webkit-backdrop-filter: blur(30px) saturate(1.6);
    backdrop-filter: blur(30px) saturate(1.6);
    box-shadow: var(--shadow);
    color: var(--ink);
  }

  .head {
    display: flex;
    align-items: center;
    gap: 8px;
    margin-bottom: 8px;
    font-size: 12px;
    color: var(--ink-2);
  }

  .head span {
    flex: 1;
  }

  .head button {
    display: grid;
    place-items: center;
    width: 28px;
    height: 28px;
    margin: -6px -8px -6px 0;
    border: none;
    border-radius: var(--radius-sm);
    background: transparent;
    color: var(--ink-2);
  }

  .head button:hover {
    background: var(--stroke);
  }

  strong {
    display: block;
    font-weight: 600;
  }

  p {
    margin: 4px 0 0;
    color: var(--ink-2);
  }
</style>
