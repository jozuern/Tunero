<script lang="ts" module>
  /** What changes with each build: the version and counts, and the links between the pages. */
  export interface Facts {
    version: string;
    checkCount: number;
    tweakCount: number;
    download: string;
    classicHref: string;
    otherHref: string;
    /** The size of Tunero.exe in MB, when GitHub told the build. */
    sizeMb?: number;
    /** The pictures of the real app (DesktopPage.astro), in the order of their window. */
    screens: Screen[];
  }

  export interface Screen {
    id: 'overview' | 'tweaks' | 'search' | 'system-info';
    src: string;
    srcset: string;
    /** The picture in full size. */
    full: string;
    width: number;
    height: number;
  }
</script>

<script lang="ts">
  // The demo PC: wallpaper, icons, windows, notifications, Start and the taskbar, all driven by one DesktopStore.
  import { onMount } from 'svelte';
  import type { Demo } from '../lib/demo.ts';
  import type { DesktopStrings } from '../i18n/desktop-en.ts';
  import type { Links } from '../lib/desktop-data.ts';
  import { DesktopStore, provideStore } from './store.svelte.ts';
  import Taskbar from './Taskbar.svelte';
  import StartMenu from './StartMenu.svelte';
  import Toasts from './Toasts.svelte';
  import DesktopIcons from './DesktopIcons.svelte';
  import Window from './Window.svelte';
  import TuneroApp from './app/TuneroApp.svelte';
  import Wallpaper from './wallpaper/Wallpaper.svelte';
  import Dive from './Dive.svelte';
  import Boot from './Boot.svelte';
  import PhoneStrip from './PhoneStrip.svelte';
  import Hero from './Hero.svelte';
  import Widget from './Widget.svelte';
  import Compare from './Compare.svelte';
  import DownloadNote from './DownloadNote.svelte';
  import Trust from './windows/Trust.svelte';
  import Notepad from './windows/Notepad.svelte';
  import Settings from './windows/Settings.svelte';
  import Screens from './windows/Screens.svelte';
  import type { TrustItem } from '../i18n/en.ts';
  import type { AppStrings } from './app/appKeys.ts';

  let {
    demo,
    copy,
    lang,
    facts,
    app,
    trust,
    changelog,
    links,
    winget,
  }: {
    demo: Demo;
    copy: DesktopStrings;
    lang: 'en' | 'de';
    facts: Facts;
    app: AppStrings;
    trust: { intro: string; items: TrustItem[] };
    changelog: { entries: { version: string; body: string }[]; href: string };
    links: Links;
    /** The winget command, while winget has Tunero. */
    winget?: string;
  } = $props();

  // svelte-ignore state_referenced_locally
  // One store for the life of the page, made from the demo it starts with (the demo never changes).
  const store = provideStore(new DesktopStore(demo));
  let ready = $state(false);
  // Read from <html> at once on the client (Base.astro set it before the first paint), so the shader's first frame is in
  // the visitor's theme and does not fade over from dark.
  let theme = $state<'light' | 'dark'>(typeof document !== 'undefined' && document.documentElement.dataset.theme === 'light' ? 'light' : 'dark');
  let phone = $state(false);
  let booting = $state(false);
  /** A frame after the start: see Hero. */
  let settled = $state(false);

  // The wallpaper rests while nobody can see it move: under the boot screen, under the dark blur of a change's detail
  // view, and under a window that covers all but the taskbar (maximized, or any window in the compact layout).
  const covered = $derived(
    booting ||
      store.dive !== null ||
      (store.focused !== null && (store.windows[store.focused].maximized || phone) && !store.compare),
  );

  function endBoot() {
    // The boot is in the page from the start (Boot.svelte): before the start of the desktop, or on a visit without a
    // boot, its end changes nothing (and must not save a session not yet restored).
    if (!booting) return;
    booting = false;
    store.markBootSeen();
    delete document.documentElement.dataset.boot;
  }

  onMount(() => {
    store.restore();
    // The page decided before its first paint (DesktopPage.astro): this follows it, so the boot never runs unseen. A
    // start without the boot (animation effects off, or seen before) counts as seen for the rest of the visit.
    booting = document.documentElement.dataset.boot === 'pending';
    if (!booting) {
      delete document.documentElement.dataset.boot;
      if (!store.state.bootSeen) store.markBootSeen();
    }
    ready = true;
    requestAnimationFrame(() => (settled = true));
    const narrow = matchMedia('(max-width: 899px)');
    const onWidth = () => (phone = narrow.matches);
    onWidth();
    narrow.addEventListener('change', onWidth);
    const onResize = () => store.fit();
    window.addEventListener('resize', onResize);
    // Every Install on the desktop is a plain link to the exe: after a click on one, a note says what comes next.
    const onInstall = (event: MouseEvent) => {
      if (event.target instanceof Element && event.target.closest(`a[href="${facts.download}"]`)) store.downloadNote = true;
    };
    document.addEventListener('click', onInstall);
    // The theme lives on <html> (Base.astro sets it, Settings changes it); the wallpaper follows it.
    const root = document.documentElement;
    const read = () => (theme = root.dataset.theme === 'light' ? 'light' : 'dark');
    read();
    const observer = new MutationObserver(read);
    observer.observe(root, { attributes: true, attributeFilter: ['data-theme'] });
    return () => {
      observer.disconnect();
      document.removeEventListener('click', onInstall);
      narrow.removeEventListener('change', onWidth);
      window.removeEventListener('resize', onResize);
    };
  });
</script>

<div class="desktop" class:ready class:comparing={store.compare}>
  <Wallpaper clutter={store.clutter} {theme} paused={covered} />
  <DesktopIcons {copy} {links} />
  <Widget copy={copy.widget} />
  <Hero {copy} checks={facts.checkCount} tweaks={facts.tweakCount} download={facts.download} version={facts.version} sizeMb={facts.sizeMb} {winget} repo={links.repo} ready={ready && !booting && !phone} compact={phone} {settled} />

  {#if store.windows.tunero.open}
    <Window id="tunero" title="Tunero" icon="tunero" labels={copy.window}>
      <TuneroApp {app} copy={copy.app} tweakCount={facts.tweakCount} download={facts.download} checks={links.checks} />
    </Window>
  {/if}
  {#if store.windows.trust.open}
    <Window id="trust" title={copy.icons.trust} icon="folder" labels={copy.window}>
      <Trust copy={copy.explorer} items={trust.items} intro={trust.intro} />
    </Window>
  {/if}
  {#if store.windows.notepad.open}
    <Window id="notepad" title={copy.icons.notepad} icon="notepad" labels={copy.window}>
      <Notepad copy={copy.notepad} entries={changelog.entries} href={changelog.href} />
    </Window>
  {/if}
  {#if store.windows.settings.open}
    <Window id="settings" title={copy.icons.settings} icon="settings" labels={copy.window}>
      <Settings copy={copy.settings} label={copy.icons.settings} {lang} otherHref={facts.otherHref} />
    </Window>
  {/if}

  {#if store.windows.screens.open}
    <Window id="screens" title={copy.icons.screens} icon="image" labels={copy.window}>
      <Screens copy={copy.screens} screens={facts.screens} />
    </Window>
  {/if}

  {#if store.dive}
    <Dive write={store.dive.write} title={store.dive.title} copy={copy.dive} onclose={() => (store.dive = null)} />
  {/if}
  {#if phone}
    <PhoneStrip copy={copy.phone} classic={{ href: facts.classicHref, label: copy.classicPage }} watermark={copy.watermark} />
    {#if store.downloadNote}<DownloadNote {copy} download={facts.download} version={facts.version} href={links.smartscreen} alone />{/if}
  {:else}
    <Toasts {copy} running={ready && !booting} download={{ url: facts.download, version: facts.version, help: links.smartscreen }} />
  {/if}
  <StartMenu {copy} {links} />
  <Taskbar {copy} {lang} download={facts.download} version={facts.version} classicHref={facts.classicHref} {phone} />
  {#if store.compare}
    <Compare {copy} {lang} download={facts.download} version={facts.version} classicHref={facts.classicHref} {links} />
  {/if}
  {#if booting || !ready}
    <Boot copy={copy.boot} version={facts.version} checks={facts.checkCount} tweaks={facts.tweakCount} ondone={endBoot} />
  {/if}
</div>

<style>
  .desktop {
    position: fixed;
    inset: 0;
    overflow: hidden;
    user-select: none;
  }

  /* The comparison draws its own taskbar, Start and notifications on both sides of its line. */
  .comparing > :global(.taskbar),
  .comparing > :global(.start),
  .comparing > :global(.toasts),
  .comparing > :global(.window),
  .comparing > :global(.hero),
  .comparing > :global(.widget) {
    visibility: hidden;
  }

</style>
