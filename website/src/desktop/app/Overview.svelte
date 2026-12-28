<script lang="ts">
  // Overview (Views/OverviewPage.xaml, ViewModels/MainViewModel.Todo.cs): one sentence that says what needs you, one main
  // button, one list under it, and the way in for people who notice something. The scan runs by itself, as in the app.
  import { onDestroy, onMount } from 'svelte';
  import { fly, slide } from 'svelte/transition';
  import { cubicOut } from 'svelte/easing';
  import type { DesktopStrings } from '../../i18n/desktop-en.ts';
  import { useStore } from '../store.svelte.ts';
  import { animated, reducedMotion } from '../motion.ts';
  import Icon from '../Icon.svelte';
  import Rating from './Rating.svelte';
  import Details from './Details.svelte';
  import { symptomIcons } from './symptoms.ts';
  import { handOff } from './focus.ts';
  import { fill, parts, type AppKey, type AppStrings, type Page } from './appKeys.ts';
  import { changeWords, improvements, itemOf, nameOf, type Change } from '../../lib/demo-state.ts';
  import { changeKey } from '../../lib/sheet.ts';

  let { app, copy, go, download, checks }: { app: AppStrings; copy: DesktopStrings['app']; go: (page: Page) => void; download: string; /** The page of all checks. */ checks: string } = $props();
  const store = useStore();
  const demo = store.demo;

  let scanning = $state(false);
  /** Which of the parts is being read. */
  let probe = $state(0);
  let timer: ReturnType<typeof setInterval> | undefined;
  /** What a screen reader hears about a scan of this visit: that it runs, then its result. */
  let heard = $state<'nothing' | 'running' | 'result'>('nothing');

  /** The page's title: where the keyboard focus goes when the button it was on goes away. */
  let title: HTMLElement;

  function scan(event?: Event) {
    if (event) void handOff(event.currentTarget, () => title);
    if (reducedMotion()) {
      endScan();
      return;
    }
    scanning = true;
    heard = 'running';
    probe = 0;
    clearInterval(timer);
    timer = setInterval(() => {
      probe += 1;
      if (probe >= parts.length) endScan();
    }, 2600 / parts.length);
  }
  function endScan() {
    clearInterval(timer);
    scanning = false;
    heard = 'result';
    store.markScanned();
  }
  onMount(() => {
    if (!store.state.scanned) scan();
  });
  onDestroy(() => clearInterval(timer));
  // Watch Tunero fix it during a scan: the guide counts the PC as scanned and clicks the results, so the scan ends here.
  $effect(() => {
    if (store.guiding && scanning) endScan();
  });

  const full = $derived(store.view === 'full');
  /** The steps only the owner of the PC can take. */
  const own = demo.findings.filter((f) => f.fix === 'own');
  const left = $derived(improvements(demo).filter((change) => !store.applied(change)));
  const name = (change: Change) => nameOf(changeWords(demo, change), store.view);
  const many = (key: 'Dash_AlsoImprove' | 'Rec_Improve' | 'Todo_Improve', n: number) => (n === 1 ? app[`${key}One` as AppKey] : fill(app[key], n));

  const verdict = $derived(own.length === 1 ? app.Dash_NeedYouOne : fill(app.Dash_NeedYou, own.length));
  const line = $derived(left.length > 0 ? many('Dash_AlsoImprove', left.length) : app.Dash_SeeList);

  /** What the visitor took the tick from: the button leaves it out. */
  let spared = $state<string[]>([]);
  const ticked = $derived(left.filter((change) => !spared.includes(changeKey(change))));
  const button = $derived(ticked.length > 0 ? many('Rec_Improve', ticked.length) : app.Rec_ButtonNone);
  const improve = () => store.ask({ kind: 'apply', changes: ticked, title: app.Rec_Title, text: app.Rec_Intro, improves: true }, () => title);

  let listOpen = $state(false);
  /** The row whose details are open: an own step by its id, an improvement by its key. */
  let detailed = $state<string | null>(null);
  const toggle = (key: string) => (detailed = detailed === key ? null : key);

  /** The names of the settings in one line, as many as fit, then how many more. */
  const names = $derived.by(() => {
    const shown: string[] = [];
    for (const change of left) {
      if (shown.length === 3 || (shown.length > 0 && [...shown, name(change)].join('; ').length > 110)) break;
      shown.push(name(change));
    }
    return shown.join('; ') + (shown.length < left.length ? `; ${fill(app.Drift_More, left.length - shown.length)}` : '');
  });

  const startupOn = $derived(demo.startup.filter((s) => !store.applied({ kind: 'startup', id: s.id })).length);
  const notes = $derived(startupOn > demo.startupThreshold ? 1 : 0);
  /** The problems still there: the own steps, and what a fix of Tunero would solve. */
  const open = $derived(own.length + left.filter((change) => demo.findings.some((f) => f.id === change.id || f.tweak === change.id)).length);

  const rise = (node: Element) => fly(node, { y: animated(8), duration: animated(320), easing: cubicOut });
  const unfold = (node: Element) => slide(node, { duration: animated(240), easing: cubicOut });
</script>

<header class="head">
  <div>
    <h1 bind:this={title} tabindex="-1">{app.Dash_Title}</h1>
    <p class="sub">{copy.subtitle}</p>
  </div>
  <div class="tools">
    <span>{fill(app.Goal_UsedFor, app.Profile_gaming)}</span>
    {#if store.state.scanned && !scanning}
      <button type="button" class="btn" onclick={scan}><Icon name="sync" size={16} />{app.Scan_Again}</button>
    {/if}
  </div>
</header>

<!-- Always in the page: a status that arrives together with its text is often not read out. The parts running by below
     are only for the eye; as a live region each one queued up and was read long after the scan. -->
<p class="scan-status visually-hidden" role="status">{heard === 'running' ? app.Scan_Running : heard === 'result' ? verdict : ''}</p>

{#if scanning || !store.state.scanned}
  <section class="hero scanning">
    <span class="square"><Icon name="search" size={24} /></span>
    <div class="says">
      <h2>{app.Dash_VerdictPending}</h2>
      <p class="probe" aria-hidden="true">{fill(app.Scan_Probe, app[parts[Math.min(probe, parts.length - 1)]!])}</p>
      <div class="progress" aria-hidden="true"><span style:width="{(probe / parts.length) * 100}%"></span></div>
    </div>
  </section>
{:else}
  <section class="hero" in:rise>
    <span class="square caution"><Icon name="warningBig" size={24} /></span>
    <div class="says">
      <h2 class="verdict">{verdict}</h2>
      <p>{line}</p>
    </div>
    {#if left.length > 0}
      <button type="button" class="btn primary" data-auto="improve" disabled={ticked.length === 0} onclick={improve}><Icon name="sparkle" size={16} />{button}</button>
    {/if}
  </section>

  {#if store.clutter === 0}
    <section class="done">
      <Icon name="check" size={20} />
      <div>
        <strong>{copy.done.title}</strong>
        <p>{copy.done.body}</p>
        <div class="actions">
          <a class="btn primary" href={download}><Icon name="download" size={16} />{copy.done.install}</a>
          <button type="button" class="btn" disabled={store.rewinding} onclick={(event) => {
              void handOff(event.currentTarget, () => title);
              void store.undoAll();
            }}><Icon name="undo" size={16} />{copy.done.again}</button>
        </div>
      </div>
    </section>
  {/if}

  {#if !store.introRead}
    <div class="infobar">
      <Icon name="info" size={16} /><span>{app.Intro_Text}</span>
      <button type="button" class="btn" onclick={(event) => {
          void handOff(event.currentTarget, () => title);
          store.introRead = true;
        }}>{app.Intro_Dismiss}</button>
    </div>
  {/if}

  <h2 class="section">{app.Todo_Title}</h2>
  <ul class="todo">
    {#each own as finding (finding.id)}
      <li class="own">
        <div class="row">
          <span class="lead caution"><Icon name="warningBig" size={24} /></span>
          <div class="text">
            <strong>{finding.plain}</strong>
            <p>{full ? `${finding.title}. ${finding.effort}` : finding.notice}</p>
          </div>
          <button type="button" class="btn" aria-expanded={detailed === finding.id} aria-label="{app.Todo_ShowHow}: {finding.plain}" onclick={() => toggle(finding.id)}>{app.Todo_ShowHow}</button>
        </div>
        {#if detailed === finding.id}<div class="details" transition:unfold><Details item={finding} {app} {copy} /></div>{/if}
      </li>
    {/each}
    {#if left.length > 0}
      <li class="settings">
        <div class="row">
          <span class="lead"><Icon name="sparkle" size={24} /></span>
          <div class="text">
            <strong>{many('Todo_Improve', left.length)}</strong>
            {#if !listOpen}<p>{names}</p>{/if}
          </div>
          <button type="button" class="btn" aria-expanded={listOpen} onclick={() => (listOpen = !listOpen)}>{listOpen ? app.Todo_CloseList : app.Todo_LookAtThem}</button>
        </div>
        {#if listOpen}
          <div class="plan" transition:unfold>
            {#each left as change (changeKey(change))}
              {const item = $derived(itemOf(demo, change))}
              {const key = $derived(changeKey(change))}
              <div class="line">
                <input
                  type="checkbox"
                  aria-label={name(change)}
                  checked={!spared.includes(key)}
                  onchange={(event) => (spared = event.currentTarget.checked ? spared.filter((x) => x !== key) : [...spared, key])}
                />
                <div class="text">
                  <span>{name(change)}</span>
                  <p>{changeWords(demo, change).notice}</p>
                </div>
                <Rating value={item.impact} basis={item.basis} {app} />
                <button type="button" class={['chevron', { turned: detailed === key }]} aria-expanded={detailed === key} aria-label={fill(app.Card_DetailsName, name(change))} title={app.Common_Details} onclick={() => toggle(key)}><Icon name="chevronRight" size={16} /></button>
              </div>
              {#if detailed === key}<div class="details" transition:unfold><Details {item} {app} {copy} rated /></div>{/if}
            {/each}
            <p class="caption">{app.Rec_SafetyNote}</p>
          </div>
        {/if}
      </li>
    {/if}
  </ul>

  <h2 class="section">{app.SymptomTile_Title}</h2>
  <div class="frame">
    <div class="tiles">
      {#each demo.symptoms as symptom (symptom.id)}
        <button type="button" onclick={() => {
            store.symptom = symptom.id;
            go('fix');
          }}><Icon name={symptomIcons[symptom.id]} size={24} /><strong>{app[`SymptomTile_${symptom.id}` as AppKey]}</strong></button>
      {/each}
    </div>
  </div>

  <p class="checks">
    <Icon name="check" size={16} />
    <span>{fill(app.Checks_Fine, demo.checksRun - open - notes, demo.checksRun)}{notes > 0 ? `, ${fill(app.Checks_PartNotes, notes)}` : ''}.</span>
    <a href={checks} target="_blank" rel="noopener">{app.Checks_ShowAll}</a>
  </p>
{/if}

<style>
  .head {
    display: flex;
    flex-wrap: wrap;
    justify-content: space-between;
    align-items: flex-start;
    gap: 0 16px;
  }

  .tools {
    display: flex;
    align-items: center;
    gap: 16px;
    min-height: 32px;
    margin-bottom: 12px;
  }

  .hero {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 16px 24px;
    padding: 20px 24px;
    border: 1px solid var(--stroke);
    border-radius: var(--radius);
    background: var(--surface-2);
  }

  .square {
    display: grid;
    place-items: center;
    flex: none;
    width: 64px;
    height: 64px;
    border-radius: 16px;
    background: color-mix(in srgb, var(--accent) 16%, transparent);
    color: var(--accent);
  }

  .square :global(.icon) {
    width: 32px;
    height: 32px;
  }

  .caution {
    --caution: #fce100;
    color: var(--caution);
  }

  :global([data-theme='light']) .caution {
    --caution: #9d5d00;
  }

  .square.caution {
    background: color-mix(in srgb, var(--caution) 14%, transparent);
  }

  .says {
    flex: 1 1 260px;
    min-width: 0;
  }

  .says h2 {
    margin: 0;
    font-family: var(--font-display);
    font-size: 24px;
    font-weight: 600;
    line-height: 1.25;
    letter-spacing: -0.01em;
  }

  .says p {
    margin: 4px 0 0;
    color: var(--ink-2);
  }

  .probe {
    white-space: nowrap;
    overflow: hidden;
    text-overflow: ellipsis;
  }

  .progress {
    height: 3px;
    margin-top: 12px;
    border-radius: 2px;
    background: var(--stroke-strong);
    overflow: hidden;
  }

  .progress span {
    display: block;
    height: 100%;
    background: var(--accent);
  }

  .infobar {
    display: flex;
    gap: 12px;
    align-items: center;
    margin-top: 12px;
    padding: 8px 12px 8px 16px;
    border: 1px solid var(--stroke);
    border-radius: var(--radius);
    background: var(--surface-2);
  }

  .infobar span {
    flex: 1;
  }

  .infobar > :global(.icon) {
    flex: none;
    color: var(--accent);
  }

  .done {
    display: flex;
    gap: 12px;
    align-items: flex-start;
    margin-top: 12px;
    padding: 16px;
    border: 1px solid color-mix(in srgb, var(--ok) 45%, transparent);
    border-radius: var(--radius);
    background: color-mix(in srgb, var(--ok) 12%, var(--surface-2));
  }

  .done > :global(.icon) {
    flex: none;
    margin-top: 2px;
    color: var(--ok);
  }

  .done p {
    margin: 4px 0 12px;
    color: var(--ink-2);
  }

  .actions {
    display: flex;
    flex-wrap: wrap;
    gap: 8px;
  }

  .actions a {
    text-decoration: none;
  }

  .section {
    margin: 24px 0 8px;
    font-size: 16px;
    font-weight: 600;
  }

  .todo {
    margin: 0;
    padding: 0;
    border: 1px solid var(--stroke);
    border-radius: var(--radius);
    background: var(--surface-2);
    list-style: none;
  }

  .todo li + li {
    border-top: 1px solid var(--stroke);
  }

  .row {
    display: flex;
    align-items: center;
    gap: 16px;
    min-height: 64px;
    padding: 12px 16px;
  }

  .lead {
    flex: none;
    color: var(--accent);
  }

  .lead.caution {
    color: var(--caution);
  }

  .text {
    flex: 1;
    min-width: 0;
  }

  .text strong {
    font-weight: 600;
  }

  .text p {
    margin: 0;
    color: var(--ink-2);
    font-size: 12px;
  }

  .plan {
    padding: 0 16px 16px 56px;
  }

  .line {
    display: flex;
    align-items: flex-start;
    gap: 12px;
    padding: 6px 0;
  }

  .line input {
    flex: none;
    width: 20px;
    height: 20px;
    margin: 0;
    accent-color: var(--accent);
  }

  .line :global(.rating) {
    margin-top: 2px;
  }

  .caption {
    margin: 8px 0 0;
    color: var(--ink-2);
    font-size: 12px;
  }

  .chevron {
    display: grid;
    place-items: center;
    flex: none;
    width: 28px;
    height: 24px;
    border: none;
    border-radius: var(--radius-sm);
    background: transparent;
    color: var(--ink-2);
  }

  .chevron:hover {
    background: var(--stroke);
  }

  .chevron :global(.icon) {
    transition: transform 160ms;
  }

  .chevron.turned :global(.icon) {
    transform: rotate(90deg);
  }

  .details {
    margin: 0 16px 16px 56px;
    padding: 12px 16px;
    border: 1px solid var(--stroke);
    border-radius: var(--radius-sm);
    background: var(--surface);
  }

  .plan .details {
    margin: 4px 0 12px 32px;
  }

  .frame {
    container-type: inline-size;
  }

  .tiles {
    display: grid;
    grid-template-columns: repeat(2, minmax(0, 1fr));
    gap: 8px;
  }

  /* Three in a row or all six, as in the app: never one left over. */
  @container (min-width: 360px) {
    .tiles {
      grid-template-columns: repeat(3, minmax(0, 1fr));
    }
  }

  @container (min-width: 780px) {
    .tiles {
      grid-template-columns: repeat(6, minmax(0, 1fr));
    }
  }

  .tiles button {
    display: grid;
    align-content: start;
    gap: 12px;
    min-height: 96px;
    padding: 16px;
    border: 1px solid var(--stroke);
    border-radius: var(--radius);
    background: var(--surface-2);
    color: var(--ink);
    font: inherit;
    text-align: left;
  }

  .tiles button:hover {
    background: var(--stroke);
  }

  .tiles :global(.icon) {
    color: var(--accent);
  }

  .tiles strong {
    font-weight: 600;
  }

  .checks {
    display: flex;
    flex-wrap: wrap;
    align-items: center;
    gap: 4px 8px;
    margin: 16px 0 0;
  }

  .checks :global(.icon) {
    color: var(--ok);
  }

  .checks a {
    margin-left: 8px;
    color: var(--accent);
  }

  @media (max-width: 899px) {
    .hero {
      padding: 16px;
    }

    .square {
      width: 48px;
      height: 48px;
    }

    .row {
      flex-wrap: wrap;
    }

    .row .text {
      flex-basis: calc(100% - 48px);
    }

    .row .btn {
      margin-left: 40px;
    }

    .row .lead {
      align-self: flex-start;
    }

    .infobar {
      flex-wrap: wrap;
    }

    .infobar span {
      flex-basis: calc(100% - 48px);
    }

    .plan,
    .plan .details {
      padding-left: 16px;
      margin-left: 0;
    }

    .details {
      margin-left: 16px;
    }

    .line {
      flex-wrap: wrap;
    }

    .line .text {
      flex-basis: calc(100% - 40px);
    }

    .line :global(.rating) {
      margin-left: 32px;
      flex: 1;
    }

    .tiles button {
      padding: 12px;
    }
  }

  :global([data-motion='reduce']) .chevron :global(.icon) {
    transition: none;
  }
</style>
