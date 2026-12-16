'use strict';
// Child suites may create their own POSIX process groups. Select descendants by
// parent links as well as stopping the runner-owned group; never scan by port/name.
function descendants(rows, root) {
  const pairs = rows
    .trim()
    .split(/\r?\n/)
    .map(line => line.trim().split(/\s+/).map(Number))
    .filter(([pid, ppid]) => Number.isInteger(pid) && pid > 1 && Number.isInteger(ppid));
  const found = new Set([root]),
    ordered = [];
  for (let changed = true; changed;) {
    changed = false;
    for (const [pid, ppid] of pairs)
      if (pid !== root && found.has(ppid) && !found.has(pid)) {
        found.add(pid);
        ordered.push(pid);
        changed = true;
      }
  }
  return ordered.reverse();
}
module.exports = { descendants };
