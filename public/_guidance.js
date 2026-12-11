function dockingGuidance() {
  if (!P?.alive || G.sector !== 'hub') return null;
  const cargo = S.VAULT_KEYS.some(k => (me.cargo || {})[k] > 0),
    occupied = G.ships.filter(s => s !== P && s.alive && s.park).map(s => s.park - 1);
  const d = QUB3_GUIDANCE.docking(S, {
    pos: P.pos,
    velocity: P.vel,
    lo: P.lo,
    gear: G.gearDown,
    engineOff: G.engineOff,
    park: P.park,
    cargo,
    requested: G.gearDown,
    padIndex: G.dockPad,
    occupied,
  });
  if (!d) {
    G.dockPad = null;
    return null;
  }
  if (!cargo && !G.gearDown && !P.park && firstOuting().destination === 'haven') return null;
  G.dockPad = d.pad;
  const key = a => (PAD.active ? padName(BP[a]) : keyName(BK[a]));
  d.hint =
    d.phase === 'brake'
      ? `${key('brake')} brake · below 10 m/s`
      : d.phase === 'gear'
        ? `${key('gear')} lower gear`
        : d.phase === 'shutdown'
          ? `${key('engine')} engines off to settle`
          : d.phase === 'restart'
            ? `${key('engine')} restart · ${key('brake')} brake`
            : d.phase === 'descend'
              ? `${key('down')} descend · ${key('brake')} brake`
              : d.phase === 'climb'
                ? `${key('up')} climb above deck`
                : d.phase === 'parked'
                  ? `${key('engine')} restart to lift off · Esc for station services`
                  : d.action;
  return d;
}
function dockingVisual(d) {
  const marker = havenGroup?.getObjectByName('docking-guide');
  if (!marker) return;
  marker.visible = !!d;
  if (!d) return;
  const b = S.HUB_PADS[d.pad];
  marker.position.set(b.x, 2.6, b.z);
  marker.material.color.set(d.phase === 'brake' || d.phase === 'restart' ? 0xffc077 : 0x9effdf);
}
