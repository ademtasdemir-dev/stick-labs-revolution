import type { CurvePoint, StickCurveConfig } from '../types/ipc';

export function normalizePoints(rawPoints: CurvePoint[]): CurvePoint[] {
  const sorted = [...rawPoints]
    .map((p) => ({
      x: Math.max(0, Math.min(100, p.x)),
      y: Math.max(0, Math.min(100, p.y)),
    }))
    .sort((a, b) => a.x - b.x);

  if (sorted.length === 0) return [{ x: 0, y: 0 }, { x: 100, y: 100 }];
  if (sorted[0].x > 0.001) sorted.unshift({ x: 0, y: 0 });
  else sorted[0] = { x: 0, y: 0 };

  if (sorted[sorted.length - 1].x < 99.999) sorted.push({ x: 100, y: 100 });
  else sorted[sorted.length - 1] = { x: 100, y: 100 };

  const cleaned: CurvePoint[] = [sorted[0]];
  for (let i = 1; i < sorted.length; i++) {
    const prev = cleaned[cleaned.length - 1];
    const cur = sorted[i];
    if (cur.x - prev.x < 0.5 && i < sorted.length - 1) continue;
    cleaned.push({ x: cur.x, y: Math.max(prev.y, cur.y) });
  }
  cleaned[cleaned.length - 1] = { x: 100, y: 100 };
  return cleaned;
}

export function evaluateCurve(input01: number, config: StickCurveConfig): number {
  const xNorm = Math.max(0, Math.min(1, input01));
  if (xNorm <= 0) return 0;
  if (xNorm >= 1) return 1;

  const pts = normalizePoints(config.points);
  const x = xNorm * 100;
  let seg = 0;
  for (let i = 0; i < pts.length - 1; i++) {
    if (x >= pts[i].x && x <= pts[i + 1].x) {
      seg = i;
      break;
    }
  }

  const p0 = pts[seg];
  const p1 = pts[seg + 1];
  const h = p1.x - p0.x;
  if (h <= 1e-6) return Math.max(0, Math.min(1, p1.y / 100));

  const t = (x - p0.x) / h;
  if (!config.useCubicSpline || pts.length < 3) {
    return Math.max(0, Math.min(1, (p0.y + (p1.y - p0.y) * t) / 100));
  }

  const n = pts.length;
  const deltas = new Array<number>(n - 1);
  for (let i = 0; i < n - 1; i++) {
    const dx = pts[i + 1].x - pts[i].x;
    deltas[i] = dx > 1e-6 ? (pts[i + 1].y - pts[i].y) / dx : 0;
  }

  const m = new Array<number>(n).fill(0);
  m[0] = deltas[0];
  m[n - 1] = deltas[n - 2];
  for (let i = 1; i < n - 1; i++) {
    m[i] = deltas[i - 1] * deltas[i] <= 0 ? 0 : (deltas[i - 1] + deltas[i]) * 0.5;
  }
  for (let i = 0; i < n - 1; i++) {
    if (Math.abs(deltas[i]) < 1e-9) {
      m[i] = 0;
      m[i + 1] = 0;
    } else {
      const a = m[i] / deltas[i];
      const b = m[i + 1] / deltas[i];
      const s = a * a + b * b;
      if (s > 9) {
        const tau = 3 / Math.sqrt(s);
        m[i] = tau * a * deltas[i];
        m[i + 1] = tau * b * deltas[i];
      }
    }
  }

  const t2 = t * t;
  const t3 = t2 * t;
  const h00 = 2 * t3 - 3 * t2 + 1;
  const h10 = t3 - 2 * t2 + t;
  const h01 = -2 * t3 + 3 * t2;
  const h11 = t3 - t2;

  const yVal = h00 * p0.y + h10 * h * m[seg] + h01 * p1.y + h11 * h * m[seg + 1];
  return Math.max(0, Math.min(1, yVal / 100));
}

export function transformStick(rawX: number, rawY: number, config: StickCurveConfig) {
  const mag = Math.hypot(rawX, rawY);
  const inner = Math.max(0, Math.min(45, config.innerDeadzone)) / 100;
  const outer = Math.max(55, Math.min(100, config.outerDeadzone)) / 100;
  const anti = Math.max(0, Math.min(35, config.antiDeadzone)) / 100;

  if (mag <= inner || outer <= inner) {
    return { outX: 0, outY: 0, outMag: 0 };
  }
  const norm = Math.max(0, Math.min(1, (mag - inner) / (outer - inner)));
  const curved = evaluateCurve(norm, config);
  const outMag = Math.max(0, Math.min(1, anti + curved * (1 - anti)));
  const scale = outMag / mag;
  return {
    outX: Math.max(-1, Math.min(1, rawX * scale)),
    outY: Math.max(-1, Math.min(1, rawY * scale)),
    outMag,
  };
}
