<script lang="ts">
  // After a click on Install: a notification that says the download runs and where to read what to do when Windows
  // warns at the first start. The classic page says the same under its download button; without it the visitor meets
  // the SmartScreen warning with no word about it. It stays until it is closed.
  import { fly } from 'svelte/transition';
  import type { DesktopStrings } from '../i18n/desktop-en.ts';
  import { useStore } from './store.svelte.ts';
  import { animated } from './motion.ts';
  import Icon from './Icon.svelte';
  import TuneroMark from './TuneroMark.svelte';

  let {
    copy,
    version,
    href,
    alone = false,
  }: {
    copy: DesktopStrings;
    version: string;
    /** The answer on the classic page. */
    href: string;
    /** The compact layout has no notifications to stand among: it places itself above the taskbar. */
    alone?: boolean;
  } = $props();
  const store = useStore();

  const motion = (node: Element) => fly(node, { x: animated(360), duration: animated(260), opacity: 0 });
</script>

<div class="note" class:alone role="status" in:motion out:motion>
  <div class="head">
    <TuneroMark size={16} />
    <span>Tunero</span>
    <button type="button" aria-label={copy.dismiss} title={copy.dismiss} onclick={() => (store.downloadNote = false)}>
      <Icon name="dismiss" size={16} />
    </button>
  </div>
  <strong>{copy.downloadNote.title}</strong>
  <p>{copy.downloadNote.body.replace('{0}', version)} <a {href}>{copy.downloadNote.link}</a></p>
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
</style>
