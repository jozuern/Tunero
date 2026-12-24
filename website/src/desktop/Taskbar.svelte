<script lang="ts">
  import { onMount } from 'svelte';
  import type { WindowId } from '../lib/demo-state.ts';
  import type { DesktopStrings } from '../i18n/desktop-en.ts';
  import { scale } from 'svelte/transition';
  import { useStore } from './store.svelte.ts';
  import { animated } from './motion.ts';
  import Icon from './Icon.svelte';
  import TuneroMark from './TuneroMark.svelte';
  import { startupIcons } from './startup.ts';
  import Watermark from './Watermark.svelte';
  import { onSoundChange, setSound, soundOn } from './sound.ts';
  import type { IconName } from './icons.ts';

  let {
    copy,
    lang,
    download,
    version,
    classicHref,
    phone,
  }: { copy: DesktopStrings; lang: string; download: string; version: string; classicHref: string; phone: boolean } = $props();

  // The compact layout on something that is not a Windows PC (a tablet turned upright, a Mac's narrow window): it cannot
  // run the app, so Install copies the link to open on a PC. A Windows PC with a narrow browser window gets the download.
  let windowsPc = $state(true);
  onMount(() => {
    windowsPc = /Windows/.test(navigator.userAgent);
  });
  let copied = $state(false);
  async function copyLink() {
    try {
      await navigator.clipboard.writeText(download);
      copied = true;
      setTimeout(() => (copied = false), 4000);
    } catch {
      location.href = download;
    }
  }

  const store = useStore();
  let sound = $state(false);
  onMount(() => {
    sound = soundOn();
    return onSoundChange(() => (sound = soundOn()));
  });
  const pinned: { id: WindowId; icon: IconName | 'tunero'; label: string }[] = $derived([
    { id: 'trust', icon: 'folder', label: copy.icons.explorer },
    { id: 'tunero', icon: 'tunero', label: copy.icons.tunero },
    { id: 'notepad', icon: 'notepad', label: copy.icons.notepad },
    { id: 'settings', icon: 'settings', label: copy.icons.settings },
    // Not pinned: its button is there while its window is, as Windows does it.
    ...(store.windows.screens.open ? [{ id: 'screens' as const, icon: 'image' as const, label: copy.icons.screens }] : []),
  ]);

  // Empty in the page's HTML (it would be the time of the build) until the browser fills it in.
  let now = $state<Date | null>(null);
  onMount(() => {
    now = new Date();
    const timer = setInterval(() => (now = new Date()), 15000);
    return () => clearInterval(timer);
  });
  const locale = $derived(lang === 'de' ? 'de-DE' : 'en-US');
  // As Windows shows it: 4:08 PM in English, 16:08 in German.
  const time = $derived(now?.toLocaleTimeString(locale, { hour: lang === 'de' ? '2-digit' : 'numeric', minute: '2-digit' }) ?? '');
  const date = $derived(now?.toLocaleDateString(locale, { day: '2-digit', month: '2-digit', year: 'numeric' }) ?? '');

  const pop = (node: Element) => scale(node, { start: 0.2, duration: animated(280), opacity: 0 });
  const trayItems = $derived(store.demo.startup.filter((item) => !store.applied({ kind: 'startup', id: item.id })));
</script>

<nav class="taskbar" aria-label={copy.taskbarLabel}>
  <div class="left">
    <a class="corner" href={classicHref} title={copy.classicPage}>
      <Icon name="info" size={16} />
      <span>{copy.classicPage}</span>
    </a>
    <Watermark lines={copy.watermark} />
  </div>

  <div class="center">
    <button
      type="button"
      class="tb start"
      data-anchor="start"
      class:pressed={store.startOpen}
      aria-label={copy.start}
      aria-expanded={store.startOpen}
      title={copy.start}
      onclick={(event) => {
        event.stopPropagation();
        store.startOpen = !store.startOpen;
      }}
    >
      <Icon name="grid" size={24} />
    </button>
    <button
      type="button"
      class="search"
      data-anchor="search"
      aria-label={copy.searchShort}
      title={copy.searchShort}
      onclick={(event) => {
        event.stopPropagation();
        store.startOpen = true;
      }}
    >
      <Icon name="search" size={16} />
      <span class="search-text">{copy.searchShort}</span>
      {#if store.active('search-highlights')}
        <span class="highlight" data-effect="search-highlights" title={copy.searchHighlight} aria-hidden="true"><Icon name="star" size={16} /></span>
      {/if}
    </button>
    {#each pinned as app (app.id)}
      {@const frame = store.windows[app.id]}
      <button
        type="button"
        class="tb"
        data-anchor={app.id === 'trust' ? 'explorer' : app.id}
        data-taskbar={app.id}
        class:running={frame.open}
        class:active={frame.open && !frame.minimized && store.focused === app.id}
        aria-label={app.label}
        title={app.label}
        onclick={() => store.toggle(app.id)}
      >
        {#if app.icon === 'tunero'}<TuneroMark size={24} />{:else}<Icon name={app.icon} size={24} />{/if}
      </button>
    {/each}
  </div>

  <div class="right">
    {#if phone && !windowsPc}
      <button type="button" class="install" onclick={copyLink}>
        <Icon name={copied ? 'check' : 'copy'} size={16} />
        <span>{copy.phone.install}</span>
      </button>
      {#if copied}<span class="copied" role="status">{copy.phone.copied}</span>{/if}
    {:else}
      <a class="install" href={download} title={copy.installTitle.replace('{0}', version)}>
        <Icon name="download" size={16} />
        <span>{copy.install}</span>
      </a>
    {/if}
    <span class="tray" data-anchor="tray">
      <span class="tray-apps" data-clip style:--tray-apps={store.demo.startup.length}>
        <span class="tray-icon" title={copy.trayMore}><Icon name="chevronUp" size={16} /></span>
        {#each trayItems as item (item.id)}
          <span class="tray-icon app" data-change="startup:{item.id}" title={item.title} in:pop out:pop>
            <Icon name={startupIcons[store.demo.startup.indexOf(item)]} size={16} />
          </span>
        {/each}
      </span>
      <span class="tray-icon" title={copy.network}><Icon name="wifi" size={16} /></span>
      <button
        type="button"
        class="tray-icon sound"
        aria-pressed={sound}
        title={sound ? copy.soundOff : copy.soundOn}
        aria-label={sound ? copy.soundOff : copy.soundOn}
        onclick={() => setSound(!sound)}
      >
        <Icon name={sound ? 'speaker' : 'speakerMute'} size={16} />
      </button>
    </span>
    <span class="clock" role="group" aria-label={copy.clockLabel}>
      <span>{time}</span>
      <span>{date}</span>
    </span>
  </div>
</nav>

<style>
  .taskbar {
    position: fixed;
    left: 0;
    right: 0;
    bottom: 0;
    height: 48px;
    z-index: 9000;
    display: grid;
    /* What is left of the link and the demo label, and right of the buttons, goes to the tray: the label is never cut
       short, the tray shows as many of its icons as fit. */
    grid-template-columns: minmax(max-content, 1fr) auto minmax(0, max-content);
    align-items: center;
    padding: 0 8px;
    background: var(--acrylic);
    -webkit-backdrop-filter: blur(30px) saturate(1.6);
    backdrop-filter: blur(30px) saturate(1.6);
    border-top: 1px solid var(--stroke-strong);
    color: var(--ink);
  }

  .left {
    justify-self: start;
    display: flex;
    align-items: center;
    gap: 8px;
    padding-right: 12px;
  }

  /* The demo label keeps its whole text at every width: it says that nothing here touches the visitor's computer. */
  .left :global(.watermark) {
    flex: none;
  }

  .corner {
    flex: none;
    display: flex;
    align-items: center;
    gap: 8px;
    height: 40px;
    padding: 0 12px;
    border-radius: var(--radius-sm);
    color: var(--ink);
    text-decoration: none;
    font-size: 12px;
  }

  .corner:hover,
  .tb:hover,
  .search:hover,
  .tray-icon:hover,
  .clock:hover {
    background: var(--stroke);
  }

  .center {
    display: flex;
    align-items: center;
    gap: 4px;
  }

  .tb {
    position: relative;
    display: grid;
    place-items: center;
    width: 44px;
    height: 40px;
    border: none;
    border-radius: var(--radius-sm);
    background: transparent;
    color: var(--ink);
  }

  .tb.pressed,
  .tb.active {
    background: var(--stroke-strong);
  }

  .tb.running::after {
    content: '';
    position: absolute;
    bottom: 2px;
    left: 50%;
    width: 6px;
    height: 3px;
    border-radius: 2px;
    background: var(--ink-3);
    transform: translateX(-50%);
    transition: width 150ms;
  }

  .tb.active::after {
    width: 16px;
    background: var(--accent);
  }

  .search {
    display: flex;
    align-items: center;
    gap: 8px;
    width: 168px;
    height: 32px;
    margin: 0 4px;
    padding: 0 8px 0 12px;
    border: 1px solid var(--stroke-strong);
    border-radius: 16px;
    background: var(--stroke);
    color: var(--ink-2);
    font: inherit;
    font-size: 12px;
    text-align: left;
  }

  .search-text {
    flex: 1;
    overflow: hidden;
    white-space: nowrap;
    text-overflow: ellipsis;
  }

  .highlight {
    display: grid;
    place-items: center;
    width: 22px;
    height: 22px;
    border-radius: 50%;
    background: linear-gradient(135deg, #f7b500, #e8590c);
    color: #fff;
  }

  .right {
    justify-self: end;
    display: flex;
    align-items: center;
    gap: 4px;
    min-width: 0;
    max-width: 100%;
  }

  .install {
    flex: none;
    display: flex;
    align-items: center;
    gap: 8px;
    height: 32px;
    margin-right: 8px;
    padding: 0 12px;
    border-radius: var(--radius-sm);
    background: var(--accent);
    color: var(--accent-ink);
    font-weight: 600;
    font-size: 12px;
    text-decoration: none;
    white-space: nowrap;
  }

  button.install {
    border: none;
    font-family: inherit;
  }

  .copied {
    position: fixed;
    left: 12px;
    right: 12px;
    bottom: 56px;
    padding: 12px 16px;
    border-radius: var(--radius);
    background: var(--surface-2);
    color: var(--ink);
    box-shadow: var(--shadow);
    font-size: 13px;
  }

  .install:hover {
    filter: brightness(1.08);
  }

  .tray {
    flex: 0 1 auto;
    display: flex;
    align-items: center;
    min-width: 84px;
  }

  /* The chevron and the startup programs' icons. Room for every one it starts with, so Install does not move when they
     leave the tray. Where the taskbar is full it gets narrower, and the icons that no longer fit go to a second row
     that is cut off, as Windows moves them behind the chevron; the next one moves up when one leaves. */
  .tray-apps {
    flex: 0 1 auto;
    display: flex;
    flex-wrap: wrap;
    justify-content: flex-end;
    align-content: flex-start;
    width: calc((var(--tray-apps) + 1) * 28px);
    min-width: 28px;
    height: 40px;
    overflow: hidden;
  }

  button.tray-icon {
    border: none;
    background: transparent;
    color: inherit;
    padding: 0;
  }

  .tray-icon {
    flex: none;
    display: grid;
    place-items: center;
    width: 28px;
    height: 40px;
    border-radius: var(--radius-sm);
  }

  .clock {
    flex: none;
    display: flex;
    flex-direction: column;
    align-items: flex-end;
    justify-content: center;
    height: 40px;
    padding: 0 8px;
    border-radius: var(--radius-sm);
    font-size: 12px;
    line-height: 1.3;
  }

  /* Wide screens have room for both sides in equal columns: Start and the buttons sit in the middle. */
  @media (min-width: 1600px) {
    .taskbar {
      grid-template-columns: 1fr auto 1fr;
    }
  }

  /* Below this the clock goes, so the tray keeps a few of its icons next to the link's name and the demo label. */
  @media (max-width: 1023px) {
    .clock {
      display: none;
    }
  }

  /* And below this the link keeps only its icon (its name stays its title and its accessible name). */
  @media (max-width: 959px) {
    .corner span {
      display: none;
    }
  }

  @media (max-width: 899px) {
    .taskbar {
      grid-template-columns: auto 1fr;
      padding: 0 4px;
    }

    .left,
    .search,
    .tray,
    .clock {
      display: none !important;
    }

    .tb {
      width: 40px;
    }

    .install {
      margin-right: 4px;
      padding: 0 10px;
    }
  }

  @media (max-width: 1180px) {
    .search {
      width: 44px;
      padding: 0;
      justify-content: center;
      border: none;
      background: transparent;
    }

    .search-text {
      display: none;
    }
  }

</style>
