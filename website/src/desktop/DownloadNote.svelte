<script lang="ts">
  // After a click on Install: a notification that says the download runs and where to read what to do when Windows
  // warns at the first start. The classic page says the same under its download button; without it the visitor meets
  // the SmartScreen warning with no word about it. It stays until it is closed. On a device that is not a Windows PC (a
  // Mac, a tablet) the exe cannot run: the note says so and offers the link to copy for the PC instead.
  import { onMount } from 'svelte';
  import { fly } from 'svelte/transition';
  import type { DesktopStrings } from '../i18n/desktop-en.ts';
  import { useStore } from './store.svelte.ts';
  import { animated } from './motion.ts';
  import Icon from './Icon.svelte';
  import TuneroMark from './TuneroMark.svelte';

  let {
    copy,
    download,
    version,
    href,
    alone = false,
  }: {
    copy: DesktopStrings;
    /** The exe's address, to copy on a device that cannot run it. */
    download: string;
    version: string;
    /** The answer on the classic page. */
    href: string;
    /** The compact layout has no notifications to stand among: it places itself above the taskbar. */
    alone?: boolean;
  } = $props();
  const store = useStore();

  let windowsPc = $state(true);
  onMount(() => {
    windowsPc = /Windows/.test(navigator.userAgent);
  });
  let copied = $state(false);
  async function copyLink() {
    try {
      await navigator.clipboard.writeText(download);
      copied = true;
    } catch {
      // No clipboard access: the address stays in the note to select by hand.
    }
  }

  const motion = (node: Element) => fly(node, { x: animated(360), duration: animated(260), opacity: 0 });
</script>

<div class={['note', { alone }]} role="status" in:motion out:motion>
  <div class="head">
    <TuneroMark size={16} />
    <span>Tunero</span>
    <button type="button" aria-label={copy.dismiss} title={copy.dismiss} onclick={() => (store.downloadNote = false)}>
      <Icon name="dismiss" size={16} />
    </button>
  </div>
  {#if windowsPc}
    <strong>{copy.downloadNote.title}</strong>
    <p>{copy.downloadNote.body.replace('{0}', version)} <a {href}>{copy.downloadNote.link}</a></p>
  {:else}
    <strong>{copy.downloadNote.other.title}</strong>
    <p>{copy.downloadNote.other.body}</p>
    <p class="link"><code>{download}</code></p>
    <button type="button" class="copy" onclick={copyLink}>
      <Icon name={copied ? 'check' : 'copy'} size={16} />{copied ? copy.phone.copied : copy.downloadNote.other.copy}
    </button>
  {/if}
</div>

<style>
  .note {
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

  .alone {
    position: fixed;
    left: 12px;
    right: 12px;
    bottom: 56px;
    z-index: 9100;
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

  .link code {
    font-family: var(--mono);
    font-size: 12px;
    overflow-wrap: anywhere;
    user-select: all;
  }

  .copy {
    display: inline-flex;
    align-items: center;
    gap: 8px;
    min-height: 32px;
    margin-top: 12px;
    padding: 4px 12px;
    border: 1px solid var(--stroke-strong);
    border-radius: var(--radius-sm);
    background: var(--surface-2);
    color: var(--ink);
    font: inherit;
    font-size: 13px;
  }

  .copy:hover {
    background: var(--stroke);
  }
</style>
