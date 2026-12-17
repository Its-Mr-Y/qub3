function dockingGuidance() {
  if (!P?.alive || G.sector !== 'hub' || P.park || G.confirmedDock) return null;
  const cargo = S.VAULT_KEYS.some(k => (me.cargo || {})[k] > 0);
  const d = QUB3_GUIDANCE.docking(S, {
    pos: P.pos,
    velocity: P.vel,
    orientation: P.q,
    gear: G.gearDown,
    engineOff: G.engineOff,
    park: P.park,
    cargo,
    requested: G.gearDown,
    hubSeconds: srvNow() / 1000,
  });
  if (!d) return null;
  const key = a => (PAD.active ? padName(BP[a]) : keyName(BK[a]));
  if (d.phase === 'gear') d.hint = key('gear') + ' lower gear';
  else if (d.phase === 'brake' && !G.engineOff) d.hint = key('brake') + ' · ' + d.action;
  else d.hint = d.action;
  return d;
}
