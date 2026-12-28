<script lang="ts">
  import { fly } from 'svelte/transition';
  import type { WindowId } from '../lib/demo-state.ts';
  import type { DesktopStrings } from '../i18n/desktop-en.ts';
  import type { Links } from '../lib/desktop-data.ts';
  import { useStore } from './store.svelte.ts';
  import { animated } from './motion.ts';
  import Icon from './Icon.svelte';
  import TuneroMark from './TuneroMark.svelte';
  import type { IconName } from './icons.ts';
  import { appIcons } from './startup.ts';

  let { copy, links, still = false }: { copy: DesktopStrings; links: Links; /** In the comparison: only shown, it answers no click or key. */ still?: boolean } = $props();
  const store = useStore();

  const windows: { id: WindowId; icon: IconName | 'tunero'; label: string }[] = $derived([
    { id: 'tunero', icon: 'tunero', label: copy.icons.tunero },
    { id: 'trust', icon: 'folder', label: copy.icons.explorer },
    { id: 'notepad', icon: 'notepad', label: copy.icons.notepad },
    { id: 'settings', icon: 'settings', label: copy.icons.settings },
    { id: 'screens', icon: 'image', label: copy.icons.screens },
  ]);
  const apps = $derived(store.demo.apps.map((app, i) => ({ ...app, icon: appIcons[i % appIcons.length] })));
  const recommendedIcons: IconName[] = ['lightbulbBig', 'star', 'notepad', 'folder'];

  let query = $state('');
  // Start opens with an empty search, as in Windows; this component outlives its panel. (Emptied when it opens, not when it
  // closes: the panel still shows the results while it leaves.)
  $effect(() => {
    if (store.startOpen) query = '';
  });
  /** Start opens with the cursor in search, as in Windows. */
  const focusNow = (node: HTMLInputElement) => {
    requestAnimationFrame(() => node.focus({ preventScroll: true }));
  };

  type Key = keyof DesktopStrings['search']['items'];
  const targets: Record<Key, { href?: string; window?: WindowId; icon: IconName | 'tunero'; /** Another site: opens in a new tab. */ external?: boolean }> = $derived({
    install: { href: links.download, icon: 'download' },
    packages: { href: links.packages, icon: 'code' },
    tunero: { window: 'tunero', icon: 'tunero' },
    screens: { window: 'screens', icon: 'image' },
    tweaks: { href: links.tweaks, icon: 'lightbulbBig' },
    leftOut: { href: links.leftOut, icon: 'question' },
    source: { href: links.repo, icon: 'source', external: true },
    faq: { href: links.faq, icon: 'question' },
    versions: { href: links.versions, icon: 'desktop' },
    remove: { href: links.remove, icon: 'undo' },
    ratings: { href: links.ratings, icon: 'star' },
    help: { href: links.issues, icon: 'chat', external: true },
    support: { href: links.support, icon: 'trophy', external: true },
    privacy: { href: links.privacy, icon: 'lock' },
    legal: { href: links.legal, icon: 'info' },
    trust: { window: 'trust', icon: 'folder' },
    changelog: { window: 'notepad', icon: 'notepad' },
    settings: { window: 'settings', icon: 'settings' },
  });
  /**
   * Search: a result matches when its title contains the query, or when each word of the query starts a word of its
   * title or its search words ("win 10" finds the Windows versions).
   */
  const results = $derived.by(() => {
    const q = query.trim().toLowerCase();
    if (!q) return [];
    const terms = q.split(/\s+/);
    return (Object.keys(copy.search.items) as Key[]).filter((key) => {
      const item = copy.search.items[key];
      const words = `${item.title} ${item.words}`.toLowerCase().split(/[\s,]+/);
      return item.title.toLowerCase().includes(q) || terms.every((term) => words.some((word) => word.startsWith(term)));
    });
  });
  let panel: HTMLElement | undefined = $state();

  function onWindowClick(event: MouseEvent) {
    if (!still && store.startOpen && panel && !panel.contains(event.target as Node)) store.startOpen = false;
  }

  function onKeydown(event: KeyboardEvent) {
    if (!still && store.startOpen && event.key === 'Escape') {
      store.startOpen = false;
      (document.querySelector('.taskbar .start') as HTMLElement | null)?.focus();
    }
  }

  const motion = (node: Element) => fly(node, { y: animated(40), duration: animated(200), opacity: 0 });
  const appMotion = (node: Element) => fly(node, { y: animated(-24), duration: animated(260), opacity: 0 });
</script>

<svelte:window onclick={onWindowClick} onkeydown={onKeydown} />

{#if store.startOpen}
  <div class="start" bind:this={panel} role="dialog" aria-label={copy.start} transition:motion>
    <label class="searchbox">
      <Icon name="search" size={16} />
      <input type="search" bind:value={query} placeholder={copy.searchPlaceholder} aria-label={copy.searchPlaceholder} {@attach focusNow} />
      {#if store.active('search-highlights')}
        <span class="trend" data-effect="search-highlights" title={copy.searchHighlight} transition:appMotion><Icon name="star" size={16} /><span class="trend-text">{copy.searchHighlight}</span></span>
      {/if}
    </label>

    {#if query.trim()}
      <section class="results" aria-live="polite">
        <h2>{copy.search.results}</h2>
        {#each results as key (key)}
          {const item = $derived(copy.search.items[key])}
          {const target = $derived(targets[key])}
          {#snippet glyph()}
            {#if target.icon === 'tunero'}<TuneroMark size={24} />{:else}<Icon name={target.icon} size={24} />{/if}
          {/snippet}
          {#if target.href}
            <a class="result" href={target.href} target={target.external ? '_blank' : undefined} rel={target.external ? 'noopener' : undefined}>
              {@render glyph()}<span><strong>{item.title}</strong>{item.body}</span>
            </a>
          {:else}
            <button type="button" class="result" onclick={() => store.open(target.window!)}>
              {@render glyph()}<span><strong>{item.title}</strong>{item.body}</span>
            </button>
          {/if}
        {:else}
          <p class="none">{copy.search.none}</p>
          <p class="none">{copy.search.noneHint} <a href={links.details}>{copy.classicPage}</a></p>
        {/each}
      </section>
    {:else}
    {#if store.active('search-highlights')}
      <section class="trending" data-effect="search-highlights" transition:appMotion>
        <h2>{copy.search.trending}</h2>
        <ul>
          {#each copy.search.trendingItems as item (item)}<li><Icon name="star" size={16} />{item}</li>{/each}
        </ul>
      </section>
    {/if}
    <h2>{copy.pinned}</h2>
    <div class="grid">
      {#each windows as item (item.id)}
        <button type="button" class="tile" onclick={() => store.open(item.id)}>
          {#if item.icon === 'tunero'}<TuneroMark size={32} />{:else}<Icon name={item.icon} size={32} />{/if}
          <span>{item.label}</span>
        </button>
      {/each}
      <a class="tile" href={links.repo} target="_blank" rel="noopener">
        <Icon name="source" size={32} />
        <span>{copy.icons.source}<span class="visually-hidden">, {copy.sourceHint}</span></span>
      </a>
      {#each apps as app (app.id)}
        {#if !store.applied({ kind: 'app', id: app.id })}
          <span class="tile static" data-change="app:{app.id}" out:appMotion in:appMotion>
            <Icon name={app.icon} size={32} />
            <span>{app.title}</span>
          </span>
        {/if}
      {/each}
    </div>

    {#if store.active('start-recommended')}
      <section class="recommended" data-effect="start-recommended" transition:appMotion>
        <h2>{copy.recommended}</h2>
        <ul>
          {#each copy.recommendedItems as item, i (item)}
            <li><Icon name={recommendedIcons[i]} size={24} /><span>{item}</span></li>
          {/each}
        </ul>
      </section>
    {/if}

    {/if}

    <footer>
      <span class="user">
        <span class="avatar"><Icon name="person" size={20} />{#if store.active('start-account')}<span class="badge" data-effect="start-account"></span>{/if}</span>
        {copy.user}
      </span>
      {#if store.active('start-account')}
        <span class="nag" data-effect="start-account" transition:appMotion>{copy.accountNag}</span>
      {/if}
      <span class="power" title={copy.power}><Icon name="power" size={20} /></span>
    </footer>
  </div>
{/if}

<style>
  .start {
    position: fixed;
    left: 50%;
    bottom: 60px;
    z-index: 8500;
    width: min(640px, calc(100vw - 24px));
    max-height: calc(100vh - 84px);
    overflow: auto;
    margin-left: calc(min(640px, calc(100vw - 24px)) / -2);
    padding: 24px 32px 0;
    border: 1px solid var(--stroke-strong);
    border-radius: var(--radius);
    background: var(--acrylic-strong);
    -webkit-backdrop-filter: blur(40px) saturate(1.6);
    backdrop-filter: blur(40px) saturate(1.6);
    box-shadow: var(--shadow);
    color: var(--ink);
  }

  .searchbox {
    display: flex;
    align-items: center;
    gap: 12px;
    height: 36px;
    padding: 0 12px;
    border: 1px solid var(--stroke-strong);
    border-bottom: 2px solid var(--accent);
    border-radius: var(--radius-sm);
    background: var(--surface-2);
    color: var(--ink-2);
  }

  .searchbox input {
    flex: 1;
    min-width: 0;
    border: none;
    background: transparent;
    color: var(--ink);
    font: inherit;
    outline: none;
  }

  .trend {
    display: flex;
    align-items: center;
    gap: 4px;
    padding: 2px 8px;
    border-radius: var(--radius-sm);
    background: linear-gradient(135deg, #f7b500, #e8590c);
    /* Dark text: white reaches only 1.8:1 on the yellow end. */
    color: #1a1a1a;
    font-size: 12px;
    white-space: nowrap;
  }

  h2 {
    margin: 24px 0 12px;
    font-size: 14px;
    font-weight: 600;
  }

  .grid {
    display: grid;
    grid-template-columns: repeat(auto-fill, minmax(88px, 1fr));
    gap: 4px;
  }

  .tile {
    display: flex;
    flex-direction: column;
    align-items: center;
    gap: 8px;
    padding: 12px 4px 8px;
    border: none;
    border-radius: var(--radius-sm);
    background: transparent;
    color: var(--ink);
    font: inherit;
    font-size: 12px;
    text-align: center;
    text-decoration: none;
  }

  .tile span {
    overflow: hidden;
    max-width: 100%;
    text-overflow: ellipsis;
    white-space: nowrap;
  }

  .tile:not(.static):hover {
    background: var(--stroke);
  }

  .static {
    color: var(--ink-2);
  }

  .result {
    display: flex;
    align-items: center;
    gap: 16px;
    width: 100%;
    padding: 12px;
    border: none;
    border-radius: var(--radius-sm);
    background: none;
    color: var(--ink);
    font: inherit;
    text-align: left;
    text-decoration: none;
  }

  .result:hover {
    background: var(--stroke);
  }

  .result span {
    display: flex;
    flex-direction: column;
    color: var(--ink-2);
    font-size: 12px;
  }

  .result strong {
    color: var(--ink);
    font-size: 14px;
    font-weight: 400;
  }

  .none {
    margin: 0 0 8px;
    color: var(--ink-2);
  }

  .none a {
    color: var(--accent);
  }

  .trending ul {
    display: flex;
    flex-wrap: wrap;
    gap: 8px;
  }

  .trending li {
    display: flex;
    align-items: center;
    gap: 8px;
    padding: 6px 12px;
    border: 1px solid var(--stroke-strong);
    border-radius: var(--radius-sm);
    color: var(--ink);
  }

  ul {
    display: grid;
    grid-template-columns: 1fr 1fr;
    gap: 4px 16px;
    margin: 0;
    padding: 0;
    list-style: none;
  }

  li {
    display: flex;
    align-items: center;
    gap: 12px;
    padding: 8px;
    color: var(--ink-2);
  }

  /* Stays at the foot of Start when a short browser window makes the panel scroll, as the account and power buttons
     do in Windows. */
  footer {
    position: sticky;
    bottom: 0;
    display: flex;
    align-items: center;
    gap: 16px;
    margin: 24px -32px 0;
    padding: 12px 32px;
    border-top: 1px solid var(--stroke);
    background: linear-gradient(var(--stroke), var(--stroke)), var(--acrylic-strong);
    -webkit-backdrop-filter: blur(40px) saturate(1.6);
    backdrop-filter: blur(40px) saturate(1.6);
  }

  .user {
    display: flex;
    align-items: center;
    gap: 12px;
  }

  .avatar {
    position: relative;
    display: grid;
    place-items: center;
    width: 32px;
    height: 32px;
    border-radius: 50%;
    background: var(--stroke-strong);
  }

  .badge {
    position: absolute;
    top: -1px;
    right: -1px;
    width: 10px;
    height: 10px;
    border: 2px solid var(--bg);
    border-radius: 50%;
    background: #e8590c;
  }

  .nag {
    flex: 1;
    font-size: 12px;
    color: var(--ink-2);
  }

  .power {
    margin-left: auto;
    display: grid;
    place-items: center;
    width: 36px;
    height: 36px;
    border-radius: var(--radius-sm);
  }

  /* Phones: below the status strip, as the windows are. */
  @media (max-width: 899px) {
    .start {
      max-height: calc(100dvh - var(--strip, 64px) - 60px - 8px);
    }

    /* The search text needs the room: the highlight keeps only its star. */
    .trend-text {
      display: none;
    }
  }
</style>
