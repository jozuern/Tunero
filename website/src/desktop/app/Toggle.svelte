<script lang="ts">
  // A Fluent toggle switch with its state text beside it: after it in the app's lists, before it in Windows Settings. It
  // shows what is so, not what was clicked: the app asks before a change, and the switch moves once the change is made.
  let {
    checked,
    label,
    on,
    off,
    onchange,
    stateFirst = false,
    auto,
    wordless = false,
  }: {
    checked: boolean;
    label: string;
    on: string;
    off: string;
    onchange: (value: boolean) => void;
    stateFirst?: boolean;
    /** The guided fix's target (lib/autoplay.ts). */
    auto?: string;
    /** Without the text beside it, where the column's heading says what it is (the full view's table). */
    wordless?: boolean;
  } = $props();

  function clicked(event: Event) {
    const input = event.currentTarget as HTMLInputElement;
    const wanted = input.checked;
    input.checked = checked;
    onchange(wanted);
  }
</script>

<label class={['toggle', { 'state-first': stateFirst }]} data-auto={auto} title={wordless ? (checked ? on : off) : undefined}>
  <input type="checkbox" role="switch" {checked} aria-label={label} onchange={clicked} />
  <span class="track" aria-hidden="true"><span class="thumb"></span></span>
  {#if !wordless}<span class="state">{checked ? on : off}</span>{/if}
</label>

<style>
  .toggle {
    display: inline-flex;
    align-items: center;
    gap: 12px;
    flex: none;
    cursor: pointer;
  }

  input {
    position: absolute;
    opacity: 0;
    width: 1px;
    height: 1px;
  }

  .track {
    position: relative;
    width: 40px;
    height: 20px;
    border: 1px solid var(--ink-2);
    border-radius: 10px;
    transition: background 150ms, border-color 150ms;
  }

  .thumb {
    position: absolute;
    top: 3px;
    left: 3px;
    width: 12px;
    height: 12px;
    border-radius: 50%;
    background: var(--ink-2);
    transition: transform 220ms cubic-bezier(0.1, 0.9, 0.2, 1), background 150ms;
  }

  input:checked + .track {
    background: var(--accent);
    border-color: var(--accent);
  }

  input:checked + .track .thumb {
    transform: translateX(20px);
    background: var(--accent-ink);
  }

  input:focus-visible + .track {
    outline: 2px solid var(--ink);
    outline-offset: 2px;
  }

  .state {
    min-width: 96px;
    font-size: 14px;
  }

  .state-first {
    flex-direction: row-reverse;
  }

  .state-first .state {
    min-width: 0;
    text-align: right;
  }

  :global([data-motion='reduce']) .track,
  :global([data-motion='reduce']) .thumb {
    transition: none;
  }
</style>
