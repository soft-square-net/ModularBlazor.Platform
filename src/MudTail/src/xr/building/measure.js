// MudTail XR: measuring a room with a phone's AR (WebXR, Android). The floor corners tapped in the real room become the
// outline; this module holds those points and works out the ceiling. No Three.js, so the editor can load it at once.
// World points are [x, y, z] in metres with y up; the plan uses their x and z.

/** Below this the camera is not clearly looking up (the y of its unit forward direction). */
const LOOKING_UP = 0.1;
/** A tap this near a corner already there adds nothing. */
const SAME_CORNER = 0.15;
/** A hit this far above or below the first corner is a table or a step, not the floor. */
const OFF_FLOOR = 0.25;

export async function arSupported(xr = globalThis.navigator?.xr) {
  try { return !!(await xr?.isSessionSupported('immersive-ar')); } catch { return false; }
}

/** Must be called straight from a click. `overlay` is the element the page shows over the camera. */
export const requestArSession = (overlay, xr = globalThis.navigator?.xr) => xr.requestSession('immersive-ar', {
  requiredFeatures: ['local-floor', 'hit-test', 'dom-overlay'],
  domOverlay: { root: overlay },
});

export function createMeasurement() {
  const points = [];
  let ceiling = null;
  return {
    get corners() { return points.map(([x, , z]) => [x, z]); },
    get points() { return points.map((p) => [...p]); },
    get ceiling() { return ceiling; },

    /** 'added', 'near' (already there) or 'raised' (not on the floor). */
    addCorner(p) {
      if (points.length && Math.abs(p[1] - points[0][1]) > OFF_FLOOR) return 'raised';
      if (points.some((q) => Math.hypot(q[0] - p[0], q[2] - p[2]) < SAME_CORNER)) return 'near';
      points.push([...p]);
      return 'added';
    },

    /** The ceiling's height from where the camera looks: at the top of the floor corner in the nearest direction. */
    aimCeiling(eye, forward) {
      const flat = Math.hypot(forward[0], forward[2]);
      if (points.length < 3 || forward[1] < LOOKING_UP || flat < 0.05) return false;
      const turn = ([x, , z]) => ((x - eye[0]) * forward[0] + (z - eye[2]) * forward[2]) / (Math.hypot(x - eye[0], z - eye[2]) * flat || 1);
      const corner = points.reduce((best, p) => (turn(p) > turn(best) ? p : best));
      const height = eye[1] + (Math.hypot(corner[0] - eye[0], corner[2] - eye[2]) * forward[1]) / flat - points[0][1];
      if (height < 1.8 || height > 8) return false;
      ceiling = Math.round(height * 100) / 100;
      return true;
    },

    undo() {
      if (ceiling !== null) ceiling = null;
      else points.pop();
    },
  };
}
