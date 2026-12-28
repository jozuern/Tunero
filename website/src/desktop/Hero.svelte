<script lang="ts">
  // What the visitor meets on the desktop: a headline on the wallpaper, like the clock on a lock screen, with the two
  // ways in (watch Tunero fix the PC, or fix it yourself). It steps aside while a window is open. When everything is
  // fixed, the end card counts what was done and offers the next steps.
  import { fly, fade, scale } from 'svelte/transition';
  import type { DesktopStrings } from '../i18n/desktop-en.ts';
  import { tally } from '../lib/demo-state.ts';
  import { useStore } from './store.svelte.ts';
  import { animated, reducedMotion } from './motion.ts';
  import { playGuide } from './guide.ts';
  import { fill } from './app/appKeys.ts';
  import { canTakeFocus, windowFrame } from './app/focus.ts';
  import Icon from './Icon.svelte';

  let {
    copy,
    checks,
    tweaks,
    download,
    version,
    sizeMb,
    winget,
    repo,
    ready,
    compact,
    settled,
  }: {
    copy: DesktopStrings;
    checks: number;
    tweaks: number;
    download: string;
    version: string;
    /** The size of Tunero.exe, when GitHub told the build. */
    sizeMb?: number;
    /** The winget command, while winget has Tunero. */
    winget?: string;
    /** The repository on GitHub. */
    repo: string;
    /** The desktop shows (not before the start, not under the boot): the headline can be seen. */
    ready: boolean;
    /** The compact layout, below 900 px: no headline. */
    compact: boolean;
    /** A frame after the start: what the restored session hides from then on fades instead of vanishing. */
    settled: boolean;
  } = $props();
  const store = useStore();

  const windowOpen = $derived(Object.values(store.windows).some((w) => w.open && !w.minimized));
  // In the page's HTML from the start (search engines read it there), seen once the desktop is ready. Not while Undo all
  // plays: the desktop is still filling up, and Watch would start from the middle of it.
  const intro = $derived(!compact && !store.guiding && !store.rewinding && !store.compare && !windowOpen && store.clutter > 0);
  // Not over the result of the last change: that window is read and closed first.
  const end = $derived(ready && store.finale && !store.guiding && !store.compare && !store.sheet && !store.removing && store.clutter === 0);
  const counts = $derived(tally(store.state, store.demo));

  // The headline leaves with a fade, except when the restored session hides it right at the start (a fixed PC, an open
  // window): then it was never seen and goes at once.
  const leave = (node: Element) => fade(node, { duration: settled && !reducedMotion() ? 160 : 0 });
  const swap = (node: Element) => fly(node, { y: animated(6), duration: animated(280), opacity: 0 });
  const quick = (node: Element) => fade(node, { duration: animated(160) });
  const pop = (node: Element) => scale(node, { start: 0.94, duration: animated(420), delay: animated(500), opacity: 0 });

  /**
   * The end card is a dialog: it takes the keyboard focus on its first action (Install), Escape closes it, and when it
   * goes the focus returns where it was, unless something new took it (the comparison focuses its own handle). After the
   * guided fix nothing had it (the button it was on left with its app): then the window in front gets it, else the
   * headline's first button, else Start.
   */
  function dialog(node: HTMLElement) {
    const opener = document.activeElement instanceof HTMLElement ? document.activeElement : null;
    requestAnimationFrame(() => node.querySelector<HTMLElement>('.cta')?.focus({ preventScroll: true }));
    const onKeydown = (event: KeyboardEvent) => {
      if (event.key !== 'Escape') return;
      event.stopPropagation();
      store.finale = false;
    };
    node.addEventListener('keydown', onKeydown);
    return {
      destroy() {
        node.removeEventListener('keydown', onKeydown);
        requestAnimationFrame(() => {
          const lost = !document.activeElement || document.activeElement === document.body || node.contains(document.activeElement);
          if (!lost) return;
          const next = canTakeFocus(opener) ? opener : (windowFrame(store.focused) ?? document.querySelector<HTMLElement>('.hero .cta, .taskbar .start'));
          next?.focus({ preventScroll: true });
        });
      },
    };
  }

  let copied = $state(false);
  async function copyWinget() {
    try {
      await navigator.clipboard.writeText(winget!);
      copied = true;
      setTimeout(() => (copied = false), 4000);
    } catch {
      // Without the clipboard the command is still there to select.
    }
  }

  function watch(event: MouseEvent) {
    const from = event.detail === 0 ? { x: innerWidth / 2, y: innerHeight / 2 } : { x: event.clientX, y: event.clientY };
    void playGuide(store, from);
  }
</script>

{#if intro}
  <!-- Its lines rise in by CSS (below): held while it waits, so they rise when it shows, after the boot or at once. -->
  <section class="hero" class:waiting={!ready} aria-labelledby="hero-title" out:leave>
    <h2 id="hero-title" style:--delay="150ms">{copy.hero.title}</h2>
    <p class="body" style:--delay="300ms">{copy.hero.body}</p>
    <div class="actions" style:--delay="450ms">
      <button type="button" class="cta" onclick={watch}><Icon name="play" size={20} />{copy.hero.watch}</button>
      <button type="button" class="ghost" onclick={() => store.open('tunero')}>{copy.hero.self}</button>
    </div>
    <div class="get" style:--delay="600ms">
      <p>
        <a class="out download" href={download}><Icon name="download" size={16} />{copy.hero.download}</a>
        <span class="what">{fill(copy.hero.downloadFacts, version, sizeMb ? `, ${sizeMb} MB` : '')}</span>
      </p>
      {#if winget}
        <p class="winget">
          {copy.hero.winget} <code>{winget}</code>
          <button type="button" class="small" onclick={copyWinget} aria-label={copy.hero.copy} title={copy.hero.copy}><Icon name={copied ? 'check' : 'copy'} size={16} /></button>
          <span role="status">{copied ? copy.hero.copied : ''}</span>
        </p>
      {/if}
    </div>
    <p class="facts" style:--delay="600ms">{fill(copy.hero.facts, checks, tweaks)}</p>
    <p class="more" style:--delay="600ms">
      <button type="button" class="small" onclick={() => store.open('screens')}><Icon name="image" size={16} />{copy.hero.screens}</button>
      <!-- The one .link: the comparison gives the focus back to it (Compare.svelte). -->
      <button type="button" class="link" onclick={() => (store.compare = true)}><Icon name="split" size={16} />{copy.end.compare}</button>
      <a class="out" href={repo} target="_blank" rel="noopener"><Icon name="code" size={16} />{copy.hero.source}</a>
    </p>
  </section>
{/if}

{#if store.guiding}
  <div class="guiding" role="status" transition:quick>
    {#if store.guideStep}
      {#key store.guideStep.page}
        <p class="step" in:swap>
          <b>{fill(copy.hero.step, store.guideStep.index, store.guideStep.total)}</b>
          {copy.hero.steps[store.guideStep.page]}
        </p>
      {/key}
    {/if}
    <p class="hint">{copy.hero.stop}</p>
  </div>
{/if}

{#if end}
  <div class="end" role="dialog" aria-labelledby="end-title" use:dialog in:pop out:quick>
    <span class="seal"><Icon name="check" size={32} /></span>
    <h2 id="end-title">{copy.end.title}</h2>
    <ul>
      <li>{fill(copy.end.problems, counts.problems)}</li>
      <li>{fill(copy.end.tweaks, counts.tweaks)}</li>
      <li>{fill(copy.end.startup, counts.startup)}</li>
      <li>{fill(copy.end.apps, counts.apps)}</li>
    </ul>
    <p class="note">{copy.end.note}</p>
    <div class="actions">
      <a class="cta" href={download}><Icon name="download" size={20} />{copy.end.install}</a>
      <button
        type="button"
        class="ghost"
        onclick={() => {
          store.finale = false;
          store.compare = true;
        }}><Icon name="split" size={20} />{copy.end.compare}</button
      >
    </div>
    <div class="minor">
      <button
        type="button"
        onclick={() => {
          store.finale = false;
          void store.undoAll();
        }}><Icon name="undo" size={16} />{copy.end.again}</button
      >
      <button type="button" onclick={() => (store.finale = false)}>{copy.end.close}</button>
    </div>
  </div>
{/if}

<style>
  /* Centred a little above the middle, in the band between the "Start here" tip and the small print above the taskbar,
     so on a short browser window it never runs under either; what does not fit there goes first (below). */
  .hero {
    position: absolute;
    left: clamp(132px, 12vw, 220px);
    top: 72px;
    bottom: calc(64px + 8vh);
    z-index: 1;
    display: flex;
    flex-direction: column;
    justify-content: safe center;
    width: min(680px, calc(100vw - 560px));
    color: var(--hero-ink);
    text-shadow: var(--hero-shadow);
    pointer-events: none;
  }

  .hero > * {
    pointer-events: auto;
  }

  .hero > * {
    animation: rise 600ms cubic-bezier(0.2, 0.8, 0.2, 1) var(--delay, 0ms) both;
  }

  .hero.waiting {
    visibility: hidden;
  }

  .hero.waiting > * {
    animation-play-state: paused;
  }

  @keyframes rise {
    from {
      opacity: 0;
      transform: translateY(24px);
    }
  }

  :global([data-motion='reduce']) .hero > * {
    animation: none;
  }

  h2 {
    margin: 0;
    font-family: var(--font-display);
    font-size: clamp(32px, min(4.4vw, 7.5vh), 78px);
    font-weight: 600;
    line-height: 1.02;
    letter-spacing: -0.025em;
    text-wrap: balance;
  }

  .body {
    max-width: 34em;
    margin: 20px 0 28px;
    font-size: clamp(15px, 1.15vw, 18px);
    line-height: 1.5;
    opacity: 0.88;
  }

  .actions {
    display: flex;
    flex-wrap: wrap;
    gap: 12px;
  }

  .cta,
  .ghost {
    display: inline-flex;
    align-items: center;
    gap: 10px;
    height: 48px;
    padding: 0 22px;
    border-radius: 8px;
    font: inherit;
    font-size: 16px;
    font-weight: 600;
    text-decoration: none;
    text-shadow: none;
    cursor: pointer;
  }

  .cta {
    border: 1px solid var(--accent);
    background: var(--accent);
    color: var(--accent-ink);
    box-shadow: 0 8px 28px color-mix(in srgb, var(--accent) 45%, transparent);
  }

  .cta:hover {
    filter: brightness(1.08);
  }

  .ghost {
    border: 1px solid var(--stroke-strong);
    background: var(--acrylic);
    -webkit-backdrop-filter: blur(20px) saturate(1.4);
    backdrop-filter: blur(20px) saturate(1.4);
    color: var(--ink);
  }

  .ghost:hover {
    background: var(--acrylic-strong);
  }

  .get {
    margin: 20px 0 0;
    font-size: 14px;
    line-height: 1.5;
  }

  .get p {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 0 8px;
    margin: 0;
  }

  .get .download {
    font-weight: 600;
  }

  .get code {
    font-family: var(--mono);
    font-size: 13px;
    user-select: all;
  }

  .get .small {
    justify-content: center;
    width: 24px;
    height: 24px;
  }

  .facts {
    margin: 16px 0 0;
    font-size: 13px;
    opacity: 0.7;
  }

  .more {
    display: flex;
    flex-wrap: wrap;
    gap: 4px 24px;
    margin: 8px 0 0;
    font-size: 13px;
    opacity: 0.85;
  }

  .link,
  .small,
  .out {
    display: inline-flex;
    align-items: center;
    gap: 6px;
    padding: 0;
    border: none;
    background: none;
    color: inherit;
    font: inherit;
    text-decoration: underline;
    text-underline-offset: 3px;
    cursor: pointer;
  }

  .guiding {
    position: fixed;
    bottom: 60px;
    left: 50%;
    z-index: 9650;
    display: grid;
    justify-items: center;
    gap: 2px;
    max-width: calc(100vw - 32px);
    margin: 0;
    padding: 10px 20px;
    text-align: center;
    border: 1px solid var(--stroke-strong);
    border-radius: 18px;
    background: var(--acrylic-strong);
    -webkit-backdrop-filter: blur(30px);
    backdrop-filter: blur(30px);
    color: var(--ink);
    font-size: 13px;
    transform: translateX(-50%);
    box-shadow: var(--shadow);
  }

  .guiding p {
    margin: 0;
  }

  .step {
    font-size: 15px;
  }

  .step b {
    margin-right: 6px;
    color: var(--accent);
    font-weight: 600;
  }

  .hint {
    color: var(--ink-2);
    font-size: 12px;
  }

  .end {
    position: fixed;
    left: 50%;
    top: 46%;
    z-index: 9400;
    width: min(500px, calc(100vw - 32px));
    padding: 32px;
    border: 1px solid var(--stroke-strong);
    border-radius: 12px;
    background: var(--acrylic-strong);
    -webkit-backdrop-filter: blur(40px) saturate(1.6);
    backdrop-filter: blur(40px) saturate(1.6);
    box-shadow: var(--shadow-window);
    color: var(--ink);
    translate: -50% -50%;
  }

  .seal {
    display: grid;
    place-items: center;
    width: 56px;
    height: 56px;
    margin-bottom: 16px;
    border-radius: 50%;
    background: color-mix(in srgb, var(--ok) 18%, transparent);
    color: var(--ok);
  }

  .end h2 {
    font-size: 36px;
  }

  .end ul {
    display: grid;
    gap: 4px;
    margin: 16px 0;
    padding: 0;
    list-style: none;
    font-size: 15px;
  }

  .note {
    margin: 0 0 24px;
    color: var(--ink-2);
    font-size: 13px;
    line-height: 1.5;
  }

  .minor {
    display: flex;
    flex-wrap: wrap;
    gap: 16px;
    margin-top: 16px;
  }

  .minor button {
    display: inline-flex;
    align-items: center;
    gap: 6px;
    padding: 0;
    border: none;
    background: none;
    color: var(--ink-2);
    font: inherit;
    font-size: 13px;
    text-decoration: underline;
    text-underline-offset: 3px;
    cursor: pointer;
  }

  .minor button:hover {
    color: var(--ink);
  }

  /* A short browser window (a laptop screen with the browser's bars, or zoomed in): the counts go, then the paragraph.
     The taskbar's demo label still says that nothing here touches the visitor's computer. */
  @media (max-height: 760px) {
    .winget {
      display: none;
    }
  }

  @media (max-height: 640px) {
    .facts,
    .what {
      display: none;
    }

    .get {
      margin-top: 12px;
    }

    .body {
      margin: 12px 0 20px;
    }
  }

  @media (max-height: 519px) {
    .body {
      display: none;
    }

    .actions {
      margin-top: 20px;
    }
  }

  /* The taskbar's Install stays. */
  @media (max-height: 460px) {
    .get {
      display: none;
    }
  }

  /* A narrow window as well: the headline and the buttons run to more lines, still more with the wider letters of a PC
     without Segoe UI (Linux, a Mac), so the same parts go at taller sizes already. */
  @media (max-height: 800px) and (max-width: 1199px) {
    .facts,
    .what {
      display: none;
    }
  }

  @media (max-height: 700px) and (max-width: 1199px) {
    .body {
      display: none;
    }

    .actions {
      margin-top: 20px;
    }
  }

  @media (max-height: 540px) and (max-width: 1199px) {
    .get {
      display: none;
    }
  }

  @media (max-height: 419px) {
    .more {
      display: none;
    }
  }

  /* The end card stays between the top of the screen and the taskbar, and scrolls inside where it cannot fit. */
  .end {
    top: calc((100vh - 48px) / 2);
    max-height: calc(100vh - 80px);
    overflow: auto;
  }

  @media (max-height: 600px) {
    .end {
      padding: 20px 24px;
    }

    .seal {
      display: none;
    }

    .end h2 {
      font-size: 28px;
    }

    .end ul {
      margin: 12px 0;
    }

    .note {
      margin-bottom: 16px;
    }
  }

  @media (max-width: 899px) {
    .hero {
      display: none;
    }
  }
</style>
