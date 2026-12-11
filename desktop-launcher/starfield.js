'use strict';
// The qub3.dev palette and slow drift, without ships, artwork or remote assets.
(() => {
  const canvas = document.getElementById('stars');
  const context = canvas.getContext('2d');
  if (!context) return;
  const motion = matchMedia('(prefers-reduced-motion: reduce)');
  const stars = Array.from({ length: 260 }, () => ({
    x: Math.random(),
    y: Math.random(),
    z: 0.2 + Math.random() * 0.8,
  }));
  let width = 0,
    height = 0,
    previous = 0,
    frame = 0,
    glow;
  function resize() {
    width = innerWidth;
    height = innerHeight;
    const dpr = Math.min(2, devicePixelRatio || 1);
    canvas.width = Math.round(width * dpr);
    canvas.height = Math.round(height * dpr);
    context.setTransform(dpr, 0, 0, dpr, 0, 0);
    glow = context.createRadialGradient(
      width * 0.78,
      height * 0.2,
      0,
      width * 0.78,
      height * 0.2,
      Math.max(width, height) * 0.7,
    );
    glow.addColorStop(0, 'rgba(255,140,80,.10)');
    glow.addColorStop(0.5, 'rgba(62,232,210,.03)');
    glow.addColorStop(1, 'rgba(0,0,0,0)');
    schedule();
  }
  function draw(now) {
    frame = 0;
    const dt = previous ? Math.min(0.05, (now - previous) / 1000) : 0;
    previous = now;
    context.clearRect(0, 0, width, height);
    context.fillStyle = glow;
    context.fillRect(0, 0, width, height);
    context.fillStyle = '#dfe8ff';
    for (const star of stars) {
      if (!motion.matches) star.x = (star.x - dt * 0.004 * star.z + 1) % 1;
      context.globalAlpha = 0.25 + 0.6 * star.z;
      context.fillRect(star.x * width, star.y * height, star.z * 1.6, star.z * 1.6);
    }
    context.globalAlpha = 1;
    if (!motion.matches && !document.hidden) frame = requestAnimationFrame(draw);
  }
  function schedule() {
    if (frame) cancelAnimationFrame(frame);
    previous = 0;
    frame = document.hidden ? 0 : requestAnimationFrame(draw);
  }
  addEventListener('resize', resize);
  document.addEventListener('visibilitychange', schedule);
  motion.addEventListener('change', schedule);
  addEventListener('pagehide', () => {
    if (frame) cancelAnimationFrame(frame);
  });
  resize();
})();
