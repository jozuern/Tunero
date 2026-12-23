<script lang="ts">
  import { onMount, type Snippet } from 'svelte';
  import type { WindowId } from '../lib/demo-state.ts';
  import { draggedTo } from '../lib/windows.ts';
  import { useStore } from './store.svelte.ts';
  import Icon from './Icon.svelte';
  import TuneroMark from './TuneroMark.svelte';
  import type { IconName } from './icons.ts';
  import { canTakeFocus, handOff, windowFrame } from './app/focus.ts';

  let {
    id,
    title,
    icon,
    labels,
    children,
  }: {
    id: WindowId;
    title: string;
    /** A Fluent icon, or 'tunero' for the mark. */
    icon: IconName | 'tunero';
    labels: { minimize: string; maximize: string; restore: string; close: string };
    children: Snippet;
  } = $props();

  const store = useStore();
  const frame = $derived(store.windows[id]);
  let element: HTMLElement;

  // Focus moves into the window when it opens and back to where it came from when it closes. What opened it is often gone
  // by then (the headline and Start leave when a window opens) or was the page itself (a restored window): then it goes to
  // the window now in front, else to this window's taskbar button, never to the page.
  onMount(() => {
    const opener = document.activeElement as HTMLElement | null;
    element.focus({ preventScroll: true });
    return () => {
      // Once the page has updated: until then the store still names this window as the one in front.
      void handOff(null, () => (canTakeFocus(opener) ? opener : (windowFrame(store.focused) ?? document.querySelector<HTMLElement>(`[data-taskbar="${id}"]`))));
    };
  });

  let drag: { pointer: number; dx: number; dy: number } | null = null;

  function startDrag(event: PointerEvent) {
    if (frame.maximized || matchMedia('(max-width: 899px)').matches || event.button !== 0 || (event.target as HTMLElement).closest('button')) return;
    drag = { pointer: event.pointerId, dx: event.clientX - frame.x, dy: event.clientY - frame.y };
    (event.currentTarget as HTMLElement).setPointerCapture(event.pointerId);
    store.focus(id);
  }

  function moveDrag(event: PointerEvent) {
    if (!drag || event.pointerId !== drag.pointer) return;
    Object.assign(frame, draggedTo(event.clientX - drag.dx, event.clientY - drag.dy, frame.width, { width: innerWidth, height: innerHeight }));
  }

  function endDrag() {
    drag = null;
  }

  function onKeydown(event: KeyboardEvent) {
    if (event.key === 'Escape') {
      event.stopPropagation();
      store.close(id);
    }
  }
</script>

<div
  bind:this={element}
  class="window"
  data-window={id}
  class:maximized={frame.maximized}
  class:minimized={frame.minimized}
  class:focused={store.focused === id}
  role="dialog"
  aria-label={title}
  tabindex="-1"
  style:left="{frame.x}px"
  style:top="{frame.y}px"
  style:width="{frame.width}px"
  style:height="{frame.height}px"
  style:z-index={frame.z}
  onpointerdown={() => store.focused !== id && store.focus(id)}
  onkeydown={onKeydown}
>
  <!-- svelte-ignore a11y_no_static_element_interactions -->
  <!-- Dragging and double click to maximize are mouse shortcuts; the caption buttons do the same by keyboard. -->
  <header
    class="titlebar"
    onpointerdown={startDrag}
    onpointermove={moveDrag}
    onpointerup={endDrag}
    onpointercancel={endDrag}
    ondblclick={(event) => {
      // A double click on a caption button is two clicks on that button, as in Windows, not one on the title bar.
      if (!(event.target as HTMLElement).closest('button')) store.toggleMaximize(id);
    }}
  >
    <span class="title">
      {#if icon === 'tunero'}<TuneroMark size={16} />{:else}<Icon name={icon} size={16} />{/if}
      {title}
    </span>
    <span class="caption">
      <button type="button" aria-label={labels.minimize} title={labels.minimize} onclick={() => store.minimize(id)}>
        <Icon name="minimize" size={16} />
      </button>
      <button
        type="button"
        aria-label={frame.maximized ? labels.restore : labels.maximize}
        title={frame.maximized ? labels.restore : labels.maximize}
        onclick={() => store.toggleMaximize(id)}
      >
        <Icon name={frame.maximized ? 'restore' : 'maximize'} size={16} />
      </button>
      <button type="button" class="close" aria-label={labels.close} title={labels.close} onclick={() => store.close(id)}>
        <Icon name="dismiss" size={16} />
      </button>
    </span>
  </header>
  <div class="body">
    {@render children()}
  </div>
</div>

<style>
  .window {
    position: absolute;
    display: flex;
    flex-direction: column;
    background: var(--bg);
    color: var(--ink);
    border: 1px solid var(--stroke-strong);
    border-radius: var(--radius);
    box-shadow: var(--shadow-window);
    overflow: hidden;
    outline: none;
    animation: open 200ms cubic-bezier(0.1, 0.9, 0.2, 1);
  }

  .window:not(.focused) {
    box-shadow: var(--shadow);
  }

  /* Windows 11's thin scroll bars instead of the browser's own. */
  .window :global(*) {
    scrollbar-width: thin;
    scrollbar-color: var(--ink-3) transparent;
  }

  .window.maximized {
    left: 0 !important;
    top: 0 !important;
    width: 100% !important;
    height: calc(100% - 48px) !important;
    border-radius: 0;
    border: none;
  }

  @media (max-width: 899px) {
    .window {
      left: 0 !important;
      top: var(--strip, 64px) !important;
      width: 100% !important;
      height: calc(100% - var(--strip, 64px) - 48px) !important;
      border-radius: 0;
      border-left: none;
      border-right: none;
    }

    .titlebar {
      touch-action: auto;
    }
  }

  .window.minimized {
    display: none;
  }

  @keyframes open {
    from {
      opacity: 0;
      transform: scale(0.96) translateY(8px);
    }
  }

  :global([data-motion='reduce']) .window {
    animation: none;
  }

  .titlebar {
    display: flex;
    align-items: center;
    justify-content: space-between;
    height: 40px;
    flex: none;
    padding-left: 16px;
    user-select: none;
    touch-action: none;
  }

  .title {
    display: flex;
    align-items: center;
    gap: 12px;
    font-size: 12px;
    color: var(--ink);
  }

  .window:not(.focused) .title {
    color: var(--ink-3);
  }

  .caption {
    display: flex;
    align-self: stretch;
  }

  .caption button {
    display: grid;
    place-items: center;
    width: 46px;
    border: none;
    background: transparent;
    color: var(--ink);
    cursor: default;
  }

  .caption button:hover {
    background: var(--stroke);
  }

  .caption .close:hover {
    background: #c42b1c;
    color: #fff;
  }

  .body {
    flex: 1;
    min-height: 0;
    overflow: hidden;
    display: flex;
    flex-direction: column;
  }
</style>
