import { useEffect, useRef, useState } from 'react';
import type { CurvePoint, StickCurveConfig } from '../types/ipc';
import { evaluateCurve, normalizePoints } from '../utils/curveMath';

interface Props {
  curve: StickCurveConfig;
  accentColor: string;
  liveMagnitude01: number;
  showLinearGhost: boolean;
  onChangePoints: (points: CurvePoint[]) => void;
}

const PAD = { left: 44, right: 20, top: 18, bottom: 34 };
const WIDTH = 560;
const HEIGHT = 330;

export function CurveCanvas({ curve, accentColor, liveMagnitude01, showLinearGhost, onChangePoints }: Props) {
  const canvasRef = useRef<HTMLCanvasElement | null>(null);
  const [dragIdx, setDragIdx] = useState<number | null>(null);

  const plotW = WIDTH - PAD.left - PAD.right;
  const plotH = HEIGHT - PAD.top - PAD.bottom;

  const toCanvas = (xPct: number, yPct: number) => ({
    cx: PAD.left + (xPct / 100) * plotW,
    cy: PAD.top + plotH - (yPct / 100) * plotH,
  });

  const toPercent = (cx: number, cy: number) => ({
    x: Math.max(0, Math.min(100, ((cx - PAD.left) / plotW) * 100)),
    y: Math.max(0, Math.min(100, ((PAD.top + plotH - cy) / plotH) * 100)),
  });

  useEffect(() => {
    const canvas = canvasRef.current;
    if (!canvas) return;
    const dpr = window.devicePixelRatio || 1;
    canvas.width = WIDTH * dpr;
    canvas.height = HEIGHT * dpr;
    const ctx = canvas.getContext('2d');
    if (!ctx) return;

    ctx.scale(dpr, dpr);
    ctx.clearRect(0, 0, WIDTH, HEIGHT);

    const styles = getComputedStyle(document.documentElement);
    const bgPlot = styles.getPropertyValue('--bg-surface-2').trim() || '#181C24';
    const gridLine = styles.getPropertyValue('--grid-line').trim() || 'rgba(255,255,255,0.07)';
    const borderCol = styles.getPropertyValue('--border-subtle').trim() || 'rgba(255,255,255,0.1)';
    const textMuted = styles.getPropertyValue('--text-muted').trim() || '#667085';
    const surface1 = styles.getPropertyValue('--bg-surface-1').trim() || '#12151B';
    const cyan = styles.getPropertyValue('--accent-primary').trim() || '#38BDF8';

    // Plot area background
    ctx.fillStyle = bgPlot;
    ctx.strokeStyle = borderCol;
    ctx.lineWidth = 1;
    ctx.beginPath();
    ctx.roundRect(PAD.left, PAD.top, plotW, plotH, 8);
    ctx.fill();
    ctx.stroke();

    // 25% grid lines and labels
    ctx.font = '11px JetBrains Mono, Consolas, monospace';
    ctx.fillStyle = textMuted;
    for (let pct = 0; pct <= 100; pct += 25) {
      const p = toCanvas(pct, pct);
      if (pct > 0 && pct < 100) {
        ctx.beginPath();
        ctx.moveTo(p.cx, PAD.top);
        ctx.lineTo(p.cx, PAD.top + plotH);
        ctx.moveTo(PAD.left, p.cy);
        ctx.lineTo(PAD.left + plotW, p.cy);
        ctx.strokeStyle = gridLine;
        ctx.stroke();
      }
      ctx.fillText(`${pct}%`, p.cx - 12, PAD.top + plotH + 20);
      ctx.fillText(`${pct}%`, 6, p.cy + 4);
    }

    // Linear Ghost Reference
    if (showLinearGhost) {
      ctx.save();
      ctx.setLineDash([5, 5]);
      ctx.beginPath();
      const s = toCanvas(0, 0);
      const e = toCanvas(100, 100);
      ctx.moveTo(s.cx, s.cy);
      ctx.lineTo(e.cx, e.cy);
      ctx.strokeStyle = textMuted;
      ctx.globalAlpha = 0.6;
      ctx.lineWidth = 1.4;
      ctx.stroke();
      ctx.restore();
    }

    // Smooth Curve Path
    ctx.beginPath();
    for (let i = 0; i <= 100; i++) {
      const yOut = evaluateCurve(i / 100, curve) * 100;
      const pt = toCanvas(i, yOut);
      if (i === 0) ctx.moveTo(pt.cx, pt.cy);
      else ctx.lineTo(pt.cx, pt.cy);
    }
    ctx.strokeStyle = accentColor;
    ctx.lineWidth = 2.6;
    ctx.stroke();

    // Live Stick Input Crosshair
    const clampedMag = Math.max(0, Math.min(1, liveMagnitude01));
    if (clampedMag > 0.01) {
      const liveX = clampedMag * 100;
      const liveY = evaluateCurve(clampedMag, curve) * 100;
      const lp = toCanvas(liveX, liveY);
      ctx.save();
      ctx.strokeStyle = cyan;
      ctx.globalAlpha = 0.5;
      ctx.lineWidth = 1;
      ctx.beginPath();
      ctx.moveTo(lp.cx, PAD.top);
      ctx.lineTo(lp.cx, PAD.top + plotH);
      ctx.moveTo(PAD.left, lp.cy);
      ctx.lineTo(PAD.left + plotW, lp.cy);
      ctx.stroke();
      ctx.restore();

      ctx.beginPath();
      ctx.arc(lp.cx, lp.cy, 5, 0, Math.PI * 2);
      ctx.fillStyle = cyan;
      ctx.fill();
    }

    // Draggable Control Points
    const pts = normalizePoints(curve.points);
    pts.forEach((pt, idx) => {
      const cp = toCanvas(pt.x, pt.y);
      const isEndpoint = idx === 0 || idx === pts.length - 1;
      ctx.beginPath();
      ctx.arc(cp.cx, cp.cy, isEndpoint ? 4 : 6.5, 0, Math.PI * 2);
      ctx.fillStyle = surface1;
      ctx.fill();
      ctx.strokeStyle = dragIdx === idx ? '#F59E0B' : accentColor;
      ctx.lineWidth = 2.4;
      ctx.stroke();
    });
  }, [curve, accentColor, liveMagnitude01, showLinearGhost, dragIdx, plotH, plotW]);

  const getPointerCoords = (e: React.PointerEvent<HTMLCanvasElement>) => {
    const rect = e.currentTarget.getBoundingClientRect();
    const scaleX = WIDTH / rect.width;
    const scaleY = HEIGHT / rect.height;
    return {
      cx: (e.clientX - rect.left) * scaleX,
      cy: (e.clientY - rect.top) * scaleY,
    };
  };

  const handlePointerDown = (e: React.PointerEvent<HTMLCanvasElement>) => {
    const { cx, cy } = getPointerCoords(e);
    const pts = normalizePoints(curve.points);
    for (let i = 1; i < pts.length - 1; i++) {
      const p = toCanvas(pts[i].x, pts[i].y);
      if (Math.hypot(p.cx - cx, p.cy - cy) <= 14) {
        setDragIdx(i);
        e.currentTarget.setPointerCapture(e.pointerId);
        return;
      }
    }
  };

  const handlePointerMove = (e: React.PointerEvent<HTMLCanvasElement>) => {
    if (dragIdx === null) return;
    const { cx, cy } = getPointerCoords(e);
    const pct = toPercent(cx, cy);
    const pts = normalizePoints(curve.points).map((p) => ({ ...p }));
    if (dragIdx <= 0 || dragIdx >= pts.length - 1) return;

    const minX = pts[dragIdx - 1].x + 3;
    const maxX = pts[dragIdx + 1].x - 3;
    const minY = pts[dragIdx - 1].y;
    const maxY = pts[dragIdx + 1].y;

    pts[dragIdx] = {
      x: Math.round(Math.max(minX, Math.min(maxX, pct.x))),
      y: Math.round(Math.max(minY, Math.min(maxY, pct.y))),
    };
    onChangePoints(pts);
  };

  const handlePointerUp = () => setDragIdx(null);

  return (
    <canvas
      ref={canvasRef}
      onPointerDown={handlePointerDown}
      onPointerMove={handlePointerMove}
      onPointerUp={handlePointerUp}
      style={{ width: '100%', height: 'auto', display: 'block', cursor: dragIdx !== null ? 'grabbing' : 'crosshair' }}
    />
  );
}
