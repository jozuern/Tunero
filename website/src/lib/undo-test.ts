// The numbers of the undo test, read from the test plan's own result (docs/vm-test-plan.md), so the page can only say
// what the plan says. A sentence that reads differently stops the build: then the page's text has to be checked too.
import { read } from './repo.ts';

export interface UndoTest {
  /** ISO date. */
  date: string;
  edition: string;
  build: string;
  from: string;
  to: string;
  applied: number;
  failed: number;
  window: number;
  notHere: number;
  values: number;
  alternatives: number;
  /** The newest run over all tweaks, on another virtual machine: Tunero read every value before and after. */
  later: { date: string; version: string; applied: number; values: number };
}

export function undoTest(plan = read('docs/vm-test-plan.md')): UndoTest {
  const find = (pattern: RegExp, what: string) => {
    const m = plan.match(pattern);
    if (!m) throw new Error(`docs/vm-test-plan.md no longer states ${what} as lib/undo-test.ts reads it; check the text of the undo test page too`);
    return m;
  };
  const run = find(
    /OK (\d{4}-\d\d-\d\d) \(\w+ (\w+) (\d+\.\d+), [^,]+, (\d+\.\d+\.\d+) to (\d+\.\d+\.\d+)\): (\d+) applied, (\d+) failed \(reserved storage: Windows servicing; the two SystemParametersInfo tweaks outside a desktop session, which apply and undo fine in the session\), (\d+) need the window, (\d+) not for this PC;[^|]*?Undo all undid (\d+) and all (\d+) registry values they wrote were back to the logged originals, everything else equal to the snapshot/,
    'the result of the run over all tweaks',
  );
  if (run[6] !== run[10]) throw new Error(`The undo test applied ${run[6]} tweaks and undid ${run[10]}: the page's lead says all of them`);
  const alternatives = find(/The (\d+) alternatives[^|]*?applied and undone one by one/, 'the alternatives');
  const later = find(
    /OK (\d{4}-\d\d-\d\d) \([^)]*, (\d+\.\d+\.\d+)\), all \d+ tweaks with `--set`[^|:]*: (\d+) applied in \d+ seconds, 0 failed,[^|]*?`--undo-all` undid them \(exit 0\): all (\d+) values the tweaks change read as before the run, also after one more restart/,
    'the later run',
  );
  return {
    date: run[1],
    edition: run[2],
    build: run[3],
    from: run[4],
    to: run[5],
    applied: Number(run[6]),
    failed: Number(run[7]),
    window: Number(run[8]),
    notHere: Number(run[9]),
    values: Number(run[11]),
    alternatives: Number(alternatives[1]),
    later: { date: later[1], version: later[2], applied: Number(later[3]), values: Number(later[4]) },
  };
}
