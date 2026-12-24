<script lang="ts">
  import type { WindowId } from '../lib/demo-state.ts';
  import type { DesktopStrings } from '../i18n/desktop-en.ts';
  import type { Links } from '../lib/desktop-data.ts';
  import { useStore } from './store.svelte.ts';
  import Icon from './Icon.svelte';
  import TuneroMark from './TuneroMark.svelte';
  import type { IconName } from './icons.ts';

  let { copy, links }: { copy: DesktopStrings; links: Links } = $props();
  const store = useStore();

  const items: { id: WindowId; icon: IconName | 'tunero'; label: string }[] = $derived([
    { id: 'tunero', icon: 'tunero', label: copy.icons.tunero },
    { id: 'trust', icon: 'folder', label: copy.icons.trust },
    { id: 'notepad', icon: 'notepad', label: copy.icons.notepad },
    { id: 'settings', icon: 'settings', label: copy.icons.settings },
    { id: 'screens', icon: 'image', label: copy.icons.screens },
  ]);
  /** The Tunero icon asks to be opened until it was opened once. */
  let opened = $state(false);
</script>

<!-- Under the before/after comparison the icons and links stay in the picture but take no focus. -->
<ul class="icons" inert={store.compare}>
  {#each items as item (item.id)}
    <li class:roomy={item.id === 'screens'}>
      <button
        type="button"
        class="tile"
        class:hint={item.id === 'tunero' && !opened && !store.state.scanned && !store.windows.tunero.open}
        onclick={() => {
          if (item.id === 'tunero') opened = true;
          store.open(item.id);
        }}
      >
        <span class="glyph">
          {#if item.icon === 'tunero'}<TuneroMark size={44} />{:else}<Icon name={item.icon} size={44} />{/if}
        </span>
        <span class="label">{item.label}</span>
        {#if item.id === 'tunero' && !opened && !store.state.scanned && !store.windows.tunero.open}
          <span class="tip">{copy.startHere}</span>
        {/if}
      </button>
    </li>
  {/each}
  <!-- A shortcut, as a desktop has them: the repository, in a new tab so the demo PC keeps its state. -->
  <li>
    <a class="tile" href={links.repo} target="_blank" rel="noopener">
      <span class="glyph">
        <Icon name="source" size={44} />
        <span class="shortcut"><Icon name="shortcut" size={12} /></span>
      </span>
      <span class="label">{copy.icons.source}<span class="visually-hidden">, {copy.sourceHint}</span></span>
    </a>
  </li>
</ul>

<!-- The website's own links, which the home page has no footer for: one click from the start, as the legal notice
     has to be. -->
<nav class="site" aria-label={copy.site.label} inert={store.compare}>
  <a href={links.legal}>{copy.site.legal}</a>
  <a href={links.privacy}>{copy.site.privacy}</a>
</nav>

<style>
  .icons {
    position: absolute;
    top: 12px;
    left: 8px;
    z-index: 1;
    display: grid;
    gap: 8px;
    margin: 0;
    padding: 0;
    list-style: none;
  }

  @media (max-width: 899px) {
    .icons {
      top: 76px;
    }
  }

  .tile {
    position: relative;
    display: flex;
    flex-direction: column;
    align-items: center;
    gap: 4px;
    width: 84px;
    padding: 8px 4px;
    border: 1px solid transparent;
    border-radius: var(--radius-sm);
    background: transparent;
    color: var(--desk-ink);
    font: inherit;
    font-size: 12px;
    text-align: center;
    text-decoration: none;
    text-shadow: var(--desk-shadow);
  }

  .tile:hover {
    background: var(--desk-hover);
    border-color: var(--desk-hover-stroke);
  }

  /* The line icons take the ink of the labels; the folder keeps its yellow. */
  .glyph {
    position: relative;
    display: grid;
    place-items: center;
    width: 48px;
    height: 48px;
    color: var(--desk-ink);
    filter: drop-shadow(0 2px 4px rgba(0, 0, 0, 0.35));
  }

  li:nth-child(2) .glyph {
    color: #ffd86b;
  }

  /* The arrow Windows puts on a shortcut's icon. */
  .shortcut {
    position: absolute;
    left: 0;
    bottom: 0;
    display: grid;
    place-items: center;
    width: 16px;
    height: 16px;
    border-radius: 3px;
    background: #fff;
    color: #1a1a1a;
    box-shadow: 0 0 0 1px rgba(0, 0, 0, 0.18);
  }

  .site {
    position: absolute;
    left: 8px;
    bottom: 56px;
    z-index: 1;
    display: grid;
    width: 84px;
    font-size: 12px;
    text-align: center;
  }

  /* 24 px tall each: small print, but a target a finger or an unsteady hand still hits (WCAG 2.5.8). */
  .site a {
    padding: 4px 0;
    line-height: 16px;
    color: var(--desk-ink);
    text-decoration: none;
    text-shadow: var(--desk-shadow);
    opacity: 0.85;
  }

  .site a:hover,
  .site a:focus-visible {
    text-decoration: underline;
    text-underline-offset: 3px;
    opacity: 1;
  }

  /* The sixth icon needs the room; the headline and Start's search open the screenshots too. */
  @media (max-height: 719px) {
    .roomy {
      display: none;
    }
  }

  /* A short browser window: the icons move closer, so the links below them keep their place. */
  @media (max-height: 619px) {
    .icons {
      gap: 0;
    }

    .tile {
      padding: 4px;
    }
  }

  /* Shorter still: the links go beside the icons instead of under them. */
  @media (max-height: 519px) {
    .site {
      left: 104px;
      display: flex;
      gap: 16px;
      width: auto;
    }
  }

  /* And on the shortest windows the icons get smaller, so the last one stays above the taskbar. */
  @media (max-height: 459px) {
    .icons {
      top: 8px;
    }

    .tile {
      padding: 2px 4px;
      gap: 2px;
    }

    .glyph {
      width: 36px;
      height: 36px;
    }

    .glyph :global(.icon) {
      --size: 32px !important;
    }

    .glyph :global(img) {
      width: 32px;
      height: 32px;
    }

    .tip {
      top: 12px;
    }
  }

  /* The pulse scales the icon and fades a soft glow behind it: transform and opacity only, which the compositor runs
     without repainting (an animated drop-shadow would repaint it on every frame for as long as the hint shows). */
  .hint .glyph {
    animation: pulse 2.4s ease-in-out infinite;
  }

  .hint .glyph::before {
    content: '';
    position: absolute;
    inset: -8px;
    z-index: -1;
    border-radius: 50%;
    background: radial-gradient(closest-side, rgba(96, 205, 255, 0.75), rgba(96, 205, 255, 0.25) 60%, transparent);
    opacity: 0;
    animation: glow 2.4s ease-in-out infinite;
  }

  @keyframes pulse {
    50% {
      transform: scale(1.1);
    }
  }

  @keyframes glow {
    50% {
      opacity: 1;
    }
  }

  .tip {
    position: absolute;
    left: calc(100% + 8px);
    top: 20px;
    padding: 4px 10px;
    border-radius: var(--radius-sm);
    background: var(--accent);
    color: var(--accent-ink);
    font-weight: 600;
    white-space: nowrap;
    text-shadow: none;
    box-shadow: var(--shadow);
  }

  .tip::before {
    content: '';
    position: absolute;
    left: -5px;
    top: 50%;
    width: 10px;
    height: 10px;
    background: inherit;
    transform: translateY(-50%) rotate(45deg);
  }

  :global([data-motion='reduce']) .hint .glyph,
  :global([data-motion='reduce']) .hint .glyph::before {
    animation: none;
  }
</style>
