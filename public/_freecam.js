// Local camera only. The real ship remains in the server simulation.
const FREECAM = { pos: new T.Vector3(), angles: new T.Euler(0, 0, 0, 'YXZ'), move: new T.Vector3(), sector: null };
function freecamAvailable() {
  return !!(R && N.ok && G.state === 'match' && P?.alive && G.sector && !G.tut && !G.hack && G.cd <= 0 && !XR.on);
}
function freecamShortcutAvailable() {
  return (
    freecamAvailable() &&
    !capture &&
    !topOverlay() &&
    (!overlayOn() || $('#menu').classList.contains('on')) &&
    !$('#suggestiondialog').open &&
    !document.activeElement?.closest('input,textarea,select,[contenteditable]:not([contenteditable="false"])')
  );
}
function toggleFreecam() {
  if (G.freecam) takeStick(false);
  else if (freecamShortcutAvailable()) startFreecam();
}
function freecamClearInput() {
  for (const k in K) K[k] = false;
  G.skLatch = 0;
  G.skPrev = {};
  G.cur.x = G.cur.y = 0;
  PAD.steer = false;
  PAD.b.forEach((held, i) => {
    if (held) PAD.used.add(i);
  });
}
function startFreecam() {
  if (!freecamAvailable()) return;
  G.released = true;
  G.freecam = true;
  FREECAM.sector = G.sector;
  P.thr = 0;
  freecamClearInput();
  $$('.screen').forEach(e => e.classList.remove('on', 'ov'));
  $('#pause').classList.remove('on');
  $('#freecam-panel').hidden = false;
  $('#hud').classList.add('freecam');
  FREECAM.pos
    .set(0, P.r + 5, P.r * 4 + 12)
    .applyQuaternion(P.vq)
    .add(P.vpos);
  FREECAM.angles.setFromQuaternion(P.vq, 'YXZ');
  cam.position.copy(FREECAM.pos);
  cam.quaternion.setFromEuler(FREECAM.angles);
  cam.fov = me.set.fov;
  cam.updateProjectionMatrix();
  COCK.visible = false;
  preview.visible = false;
  if (document.activeElement instanceof HTMLElement) document.activeElement.blur();
  unlockPointer();
  freecamHint();
}
function stopFreecam(menu = true) {
  if (!G.freecam) return;
  G.freecam = false;
  freecamClearInput();
  $('#freecam-panel').hidden = true;
  $('#hud').classList.remove('freecam');
  unlockPointer();
  if (P) {
    G.camQ = P.vq.clone();
    cam.fov = me.set.fov;
    cam.updateProjectionMatrix();
  }
  if (menu && G.state === 'match' && P?.alive) show('menu');
}
function freecamLook(dx, dy) {
  FREECAM.angles.y -= dx * 0.002 * me.set.sens;
  FREECAM.angles.x = clamp(
    FREECAM.angles.x - dy * 0.002 * me.set.sens * (me.set.inv ? -1 : 1),
    -Math.PI * 0.49,
    Math.PI * 0.49,
  );
}
function freecamHint() {
  const key = a => (PAD.active ? padActionName(a, true) : keyName(BK[a]));
  const text = `${PAD.active ? steerStick() : 'Drag mouse'} to look · ${key('thrUp')}/${key('thrDown')} forward/back · ${key('strafeL')}/${key('strafeR')} strafe · ${key('up')}/${key('down')} rise/lower · ${key('boost')} faster · ${PAD.active ? (BP.freecam == null ? '' : padName(BP.freecam) + ' return to ship · ') : keyName(BK.freecam) + ' return to ship · '}${PAD.active ? padName(BP.menu) : 'Esc'} flight deck`;
  const distance = FREECAM.pos.distanceTo(P.vpos);
  const range = distance < 1000 ? Math.round(distance) + ' m' : (distance / 1000).toFixed(1) + ' km';
  const status = G.engineOff ? 'Coasting with engines off' : 'Braking · ' + Math.round(P.vel.length()) + ' m/s';
  setT($('#freecam-controls'), text);
  setT($('#freecam-ship'), 'Ship distance: ' + range + ' · ' + status + '. The world keeps running.');
}
function freecamUpdate(dt) {
  if (!freecamAvailable() || G.sector !== FREECAM.sector) {
    stopFreecam(false);
    return false;
  }
  FREECAM.angles.y -= PAD.rx * dt * 1.8 * me.set.padSens;
  FREECAM.angles.x = clamp(
    FREECAM.angles.x - PAD.ry * dt * 1.8 * me.set.padSens * (me.set.padInv ? -1 : 1),
    -Math.PI * 0.49,
    Math.PI * 0.49,
  );
  cam.quaternion.setFromEuler(FREECAM.angles);
  FREECAM.move.set(
    clamp((act('strafeR') ? 1 : 0) - (act('strafeL') ? 1 : 0) + PAD.lx, -1, 1),
    (act('up') ? 1 : 0) - (act('down') ? 1 : 0),
    clamp((act('thrDown') ? 1 : 0) - (act('thrUp') ? 1 : 0) + PAD.ly, -1, 1),
  );
  if (FREECAM.move.lengthSq() > 1) FREECAM.move.normalize();
  FREECAM.move.applyQuaternion(cam.quaternion);
  FREECAM.pos.addScaledVector(FREECAM.move, dt * (act('boost') ? 240 : 60));
  const limit = G.bound || S.ARENA;
  if (FREECAM.pos.length() > limit) FREECAM.pos.setLength(limit);
  cam.position.copy(FREECAM.pos);
  COCK.visible = false;
  preview.visible = false;
  freecamHint();
  return true;
}
$('#freecam-exit').addEventListener('click', () => stopFreecam());
