#!/usr/bin/env node
// QUB3 admin tool: run inside the game container.  node admin.js help
const PORT = +process.env.ADMIN_PORT || 8081,
  base = `http://127.0.0.1:${PORT}`;
const [cmd, who, ...rest] = process.argv.slice(2);
const call = (p, body) =>
  fetch(
    base + p,
    body ? { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify(body) } : {},
  ).then(async r => ({ code: r.status, j: await r.json() }));
const help = `QUB3 admin
  node admin.js find <name|pid|steamid>        list matching pilots
  node admin.js rename <name|pid> <new pilot name>   rename a pilot, retaining all progress
  node admin.js transfer <disabled-user> <active-user> <source-pid>   swap pilot ownership, retaining both pilots
  node admin.js ban <name|pid|steamid> [days] [reason...]   ban (0 or no days = permanent); kicks them now
  node admin.js unban <name|pid|steamid>
  node admin.js bans                           list bans
  node admin.js credits <name|pid|steamid> <amount>   give credits (negative takes them away)
  node admin.js log [name|pid] [n]             transaction log (credits and items), newest last
  node admin.js todo                           show the to-do board on the main menu
  node admin.js todo add <text...>             add an item          todo done|undo|rm <number>
  node admin.js todo title <text...>           rename the board     todo sub <text...>  (line under the title)
  node admin.js interest                       emails registered on qub3.dev (register interest)
  node admin.js accounts                       player accounts, and playtime per tester password
  node admin.js accounts link <user> <pid|name>   make an account fly an existing pilot (they pick the pilot name again)
  node admin.js accounts reset <user>          new temporary password (signs them out everywhere)
  node admin.js accounts off|on <user>         switch an account off (signs out) or back on
  node admin.js accounts rename <user> <new>   change a username`;
(async () => {
  try {
    if (cmd === 'find') {
      const { j } = await call('/find?q=' + encodeURIComponent(who || ''));
      console.table(j);
    } else if (cmd === 'rename') {
      const { code, j } = await call('/pilot/rename', { who, to: rest.join(' ') });
      if (code !== 200) {
        console.error(j.error);
        process.exitCode = 1;
      } else console.log(`${j.before} renamed to ${j.pilot.name} (${j.pilot.pid}).`);
    } else if (cmd === 'transfer') {
      const { code, j } = await call('/accounts/transfer', { from: who, to: rest[0], expectedPid: rest[1] });
      if (code !== 200) {
        console.error(j.error);
        process.exitCode = 1;
      } else
        console.log(
          `${j.user} now flies ${j.pilot.name}; the previous pilot is retained on the disabled source account.`,
        );
    } else if (cmd === 'accounts') {
      const op = who;
      if (!op) {
        const { j } = await call('/accounts');
        console.table(j.accounts);
        console.log('Playtime per tester password:');
        console.table(
          j.testers.map(t => ({
            tester: t.tester,
            accounts: t.accounts,
            playMin: t.playMin,
            users: t.users.join(', '),
          })),
        );
      } else if (op === 'link') {
        const { j } = await call('/accounts/link', { user: rest[0], pilot: rest[1] });
        console.log(
          j.error ||
            `${rest[0]} now flies that pilot${j.was ? ' (their previous pilot ' + j.was + ' is unlinked, not deleted)' : ''}.`,
        );
      } else if (op === 'reset') {
        const { j } = await call('/accounts/reset', { user: rest[0] });
        console.log(
          j.error || `Temporary password for ${rest[0]}: ${j.password}  (they can change it after signing in)`,
        );
      } else if (op === 'off' || op === 'on') {
        const { j } = await call('/accounts/disable', { user: rest[0], off: op === 'off' });
        console.log(j.error || `${rest[0]} switched ${op}.`);
      } else if (op === 'rename') {
        const { j } = await call('/accounts/rename', { user: rest[0], to: rest[1] });
        console.log(j.error || `Renamed to ${rest[1]}.`);
      } else console.log(help);
    } else if (cmd === 'interest') {
      const { j } = await call('/interest');
      console.table(j.map(r => ({ email: r.email, when: r.at })));
      console.log(j.length + ' signups');
    } else if (cmd === 'bans') {
      const { j } = await call('/bans');
      console.table(
        Object.entries(j).map(([k, b]) => ({
          key: k,
          name: b.name || '',
          reason: b.reason,
          until: b.until ? new Date(b.until).toISOString() : 'permanent',
          by: b.by,
        })),
      );
    } else if (cmd === 'ban') {
      let days = 0,
        reason = rest;
      if (rest.length && /^\d+(\.\d+)?$/.test(rest[0])) {
        days = +rest[0];
        reason = rest.slice(1);
      }
      const { code, j } = await call('/ban', { who, days, reason: reason.join(' ') });
      console.log(
        code === 200
          ? `Banned ${j.pilot.name} (${j.banned})${days ? ' for ' + days + ' days' : ' permanently'}.`
          : j.error,
      );
      if (j.matches && j.matches.length) console.table(j.matches);
    } else if (cmd === 'unban') {
      const { code, j } = await call('/unban', { who });
      console.log(code === 200 ? 'Unbanned ' + j.unbanned.join(', ') : 'No ban found for ' + who);
    } else if (cmd === 'credits') {
      const { code, j } = await call('/credits', { who, add: rest[0] });
      console.log(
        code === 200
          ? `${j.pilot.name} now has ${j.credits} credits.`
          : j.error +
              (j.matches && j.matches.length ? ': ' + j.matches.map(m => m.name + ' (' + m.pid + ')').join(', ') : ''),
      );
    } else if (cmd === 'log') {
      const { code, j } = await call('/log', { who, n: rest[0] });
      if (code !== 200) return console.log(j.error);
      for (const e of j) {
        const parts = [];
        if (e.cr !== undefined) parts.push(`${e.cr >= 0 ? '+' : ''}${e.cr} cr (balance ${e.bal})`);
        for (const f of ['cargo', 'vault', 'destroyed'])
          if (e[f])
            parts.push(
              f +
                ' ' +
                Object.entries(e[f])
                  .map(([k, v]) => `${v > 0 && f !== 'destroyed' ? '+' : ''}${v} ${k}`)
                  .join(', '),
            );
        if (e.item) parts.push(e.item);
        if (e.fitted !== undefined) parts.push(`fitted ${e.fitted || 'nothing'} (${e.slot})`);
        console.log(
          `${e.t.slice(0, 19).replace('T', ' ')}  ${(e.name || '').padEnd(16)} ${e.k.padEnd(9)} ${parts.join(' · ')}`,
        );
      }
    } else if (cmd === 'todo') {
      const op = who,
        all = rest.join(' ');
      const { code, j } = op ? await call('/todo', { op, i: rest[0], text: all }) : await call('/todo');
      if (code !== 200) return console.log(j.error);
      console.log(j.title + (j.sub ? ' · ' + j.sub : ''));
      j.items.forEach((x, n) => console.log(`  ${n + 1}. [${x.done ? 'x' : ' '}] ${x.t}`));
    } else console.log(help);
  } catch (e) {
    console.error('Cannot reach the QUB3 server admin API on ' + base + ': ' + e.message);
    process.exitCode = 1;
  }
})();
