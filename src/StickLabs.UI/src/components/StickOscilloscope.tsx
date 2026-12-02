import { useEffect, useRef } from 'react';
import type { StickCurveConfig, StickVector } from '../types/ipc';
import { transformStick } from '../utils/curveMath';

interface Props {
  stick: StickVector;
  curve: StickCurveConfig;
  accentColor: string;
  accentSoft: string;
  showCircularity?: boolean;
  sectors?: number[];
  showCurvedGhost?: boolean;
  size?: number;
}

export function StickOscilloscope({
  stick,
  curve,
  accentColor,
  accentSoft,
  showCircularity = true,
  sectors = [],
  showCurvedGhost = true,
  size = 210,
}: Props) {
  const canvasRef = useRef<HTMLCanvasElement | null>(null);

  useEffect(() => {
    const canvas = canvasRef.current;
    if (!canvas) return;
    const dpr = window.devicePixelRatio || 1;
    canvas.width = size * dpr;
    canvas.height = size * dpr;
    const ctx = canvas.getContext('2d');
    if (!ctx) return;

    ctx.scale(dpr, dpr);
    ctx.clearRect(0, 0, size, size);

    const cx = size / 2;
    const cy = size / 2;
    const r = size * 0.42;

    const styles = getComputedStyle(document.documentElement);
    const gridLine = styles.getPropertyValue('--grid-line').trim() || 'rgba(255,255,255,0.08)';
    const gridAxis = styles.getPropertyValue('--grid-axis').trim() || 'rgba(255,255,255,0.18)';
    const okColor = styles.getPropertyValue('--status-ok').trim() || '#10B981';

    // Outer unit circle + guide rings
    ctx.beginPath();
    ctx.arc(cx, cy, r, 0, Math.PI * 2);
    ctx.strokeStyle = gridAxis;
    ctx.lineWidth = 1.2;
    ctx.stroke();

    ctx.save();
    ctx.setLineDash([3, 3]);
    ctx.beginPath();
    ctx.arc(cx, cy, r * 0.5, 0, Math.PI * 2);
    ctx.strokeStyle = gridLine;
    ctx.stroke();
    ctx.restore();

    // Crosshair axes
    ctx.beginPath();
    ctx.moveTo(cx - r, cy);
    ctx.lineTo(cx + r, cy);
    ctx.moveTo(cx, cy - r);
    ctx.lineTo(cx, cy + r);
    ctx.strokeStyle = gridLine;
    ctx.lineWidth = 1;
    ctx.stroke();

    // 360-degree Circularity Sweep Sectors
    if (showCircularity && sectors.length > 0) {
      const stepRad = (Math.PI * 2) / sectors.length;
      ctx.beginPath();
      let started = false;
      for (let i = 0; i < sectors.length; i++) {
        const val = sectors[i];
        if (val > 0.05) {
          const angle = i * stepRad;
          const px = cx + Math.cos(angle) * (val * r);
          const py = cy - Math.sin(angle) * (val * r);
          if (!started) {
            ctx.moveTo(px, py);
            started = true;
          } else {
            ctx.lineTo(px, py);
          }
        }
      }
      if (started) {
        ctx.strokeStyle = okColor;
        ctx.lineWidth = 1.6;
        ctx.stroke();
      }
    }

    // Inner deadzone ring
    const dzRadius = (curve.innerDeadzone / 100) * r;
    if (dzRadius > 1) {
      ctx.beginPath();
      ctx.arc(cx, cy, dzRadius, 0, Math.PI * 2);
      ctx.fillStyle = accentSoft;
      ctx.fill();
      ctx.strokeStyle = accentColor;
      ctx.lineWidth = 1;
      ctx.stroke();
    }

    // Outer boundary ring
    const outerRadius = (curve.outerDeadzone / 100) * r;
    if (curve.outerDeadzone < 99.8) {
      ctx.save();
      ctx.setLineDash([4, 4]);
      ctx.beginPath();
      ctx.arc(cx, cy, outerRadius, 0, Math.PI * 2);
      ctx.strokeStyle = accentColor;
      ctx.globalAlpha = 0.45;
      ctx.stroke();
      ctx.restore();
    }

    // Raw stick vector
    const rx = cx + stick.x * r;
    const ry = cy - stick.y * r;

    ctx.beginPath();
    ctx.moveTo(cx, cy);
    ctx.lineTo(rx, ry);
    ctx.strokeStyle = accentColor;
    ctx.globalAlpha = 0.55;
    ctx.lineWidth = 1.4;
    ctx.stroke();
    ctx.globalAlpha = 1;

    // Post-curve simulated ghost output dot
    if (showCurvedGhost) {
      const transformed = transformStick(stick.x, stick.y, curve);
      const gx = cx + transformed.outX * r;
      const gy = cy - transformed.outY * r;
      ctx.beginPath();
      ctx.arc(gx, gy, 5.5, 0, Math.PI * 2);
      ctx.strokeStyle = '#F59E0B';
      ctx.lineWidth = 1.8;
      ctx.stroke();
    }

    // Raw stick indicator dot
    ctx.beginPath();
    ctx.arc(rx, ry, 4.8, 0, Math.PI * 2);
    ctx.fillStyle = accentColor;
    ctx.fill();
  }, [stick, curve, accentColor, accentSoft, showCircularity, sectors, showCurvedGhost, size]);

  return <canvas ref={canvasRef} style={{ width: size, height: size, display: 'block', flexShrink: 0 }} />;
}
