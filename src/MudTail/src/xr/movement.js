// MudTail XR: movement rules as plain numbers (no Three.js), so keyboard, touch, gamepad and XR thumbsticks move the same
// way and can be tested. Yaw 0 looks along -Z; positive yaw turns left; positive pitch looks up.

export const DEADZONE = 0.18;

/** A stick axis with its dead zone removed and the rest rescaled to 0…1. */
export function deadzone(value, zone = DEADZONE) {
  const a = Math.abs(value);
  return a <= zone ? 0 : Math.sign(value) * Math.min(1, (a - zone) / (1 - zone));
}

/**
 * The step for one frame. input: { forward, strafe, up } in -1…1. 'walk' stays on the floor plane; 'fly' goes where the
 * camera looks and can rise and sink.
 */
export function moveStep({ forward = 0, strafe = 0, up = 0 }, { yaw = 0, pitch = 0, speed = 3, dt = 0.016, mode = 'walk' } = {}) {
  const length = Math.hypot(forward, strafe);
  const scale = (length > 1 ? 1 / length : 1) * speed * dt;
  const f = forward * scale;
  const s = strafe * scale;
  const flying = mode === 'fly';
  const cp = flying ? Math.cos(pitch) : 1;
  return [
    -Math.sin(yaw) * cp * f + Math.cos(yaw) * s,
    flying ? Math.sin(pitch) * f + up * speed * dt : 0,
    -Math.cos(yaw) * cp * f - Math.sin(yaw) * s,
  ];
}

/** Keys held (KeyboardEvent.code) → movement input. */
export function keysToInput(keys) {
  const axis = (plus, minus) => (plus.some((k) => keys.has(k)) ? 1 : 0) - (minus.some((k) => keys.has(k)) ? 1 : 0);
  return {
    forward: axis(['KeyW', 'ArrowUp'], ['KeyS', 'ArrowDown']),
    strafe: axis(['KeyD', 'ArrowRight'], ['KeyA', 'ArrowLeft']),
    up: axis(['KeyE', 'Space'], ['KeyQ', 'KeyC']),
    run: keys.has('ShiftLeft') || keys.has('ShiftRight'),
  };
}

/** A standard-mapping gamepad → { forward, strafe, lookX, lookY, buttons }. */
export function readGamepad(pad) {
  const axis = (i) => deadzone(pad?.axes?.[i] ?? 0);
  const down = (i) => !!pad?.buttons?.[i]?.pressed;
  return {
    forward: -axis(1) || 0,
    strafe: axis(0),
    lookX: axis(2),
    lookY: axis(3),
    buttons: { activate: down(0), back: down(1), reset: down(3), prevScene: down(4), nextScene: down(5) },
  };
}

/** Snap turning: one turn per push of the stick. Returns { turn: -1 | 0 | 1, armed }. */
export function snapTurn(x, armed, { on = 0.7, off = 0.3 } = {}) {
  if (armed && Math.abs(x) >= on) return { turn: Math.sign(x), armed: false };
  if (!armed && Math.abs(x) <= off) return { turn: 0, armed: true };
  return { turn: 0, armed };
}

/**
 * The teleport arc: a thrown point under gravity, sampled until it falls through the floor. origin and direction are
 * [x, y, z]. Returns { points, hit } where hit is the landing point or null (aimed too high or too far).
 */
export function teleportArc(origin, direction, { speed = 7, gravity = 9.8, floor = 0, step = 1 / 30, maxTime = 2.5, maxDistance = 25 } = {}) {
  const len = Math.hypot(...direction) || 1;
  const v = direction.map((d) => (d / len) * speed);
  const at = (t) => [origin[0] + v[0] * t, origin[1] + v[1] * t - 0.5 * gravity * t * t, origin[2] + v[2] * t];
  const points = [at(0)];
  for (let t = step; t <= maxTime; t += step) {
    const p = at(t);
    const prev = points[points.length - 1];
    if (prev[1] >= floor && p[1] < floor) {
      const k = (prev[1] - floor) / (prev[1] - p[1]);
      const hit = [prev[0] + (p[0] - prev[0]) * k, floor, prev[2] + (p[2] - prev[2]) * k];
      points.push(hit);
      return { points, hit: Math.hypot(hit[0] - origin[0], hit[2] - origin[2]) <= maxDistance ? hit : null };
    }
    points.push(p);
  }
  return { points, hit: null };
}
