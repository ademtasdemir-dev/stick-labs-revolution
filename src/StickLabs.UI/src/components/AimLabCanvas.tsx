import { useEffect, useRef, useState } from 'react';
import type { AimSessionRecord, StickCurveConfig, StickVector } from '../types/ipc';
import { transformStick } from '../utils/curveMath';

export type DrillMode = 'SmoothTrack' | 'ReactiveStrafe' | 'MicroFlick';

interface Props {
  rightStick: StickVector;
  activeCurve: StickCurveConfig;
  curveShareCode: string;
  drillMode: DrillMode;
  durationSeconds: number;
  sensitivity: number;
  invertY: boolean;
  running: boolean;
  onComplete: (record: AimSessionRecord) => void;
  onStop: () => void;
}

const ARENA_W = 860;
const ARENA_H = 380;
const TARGET_RADIUS = 26;

export function AimLabCanvas({
  rightStick,
  activeCurve,
  curveShareCode,
  drillMode,
  durationSeconds,
  sensitivity,
  invertY,
  running,
  onComplete,
  onStop,
}: Props) {
  const canvasRef = useRef<HTMLCanvasElement | null>(null);
  const stickRef = useRef(rightStick);
  const curveRef = useRef(activeCurve);
  const sensRef = useRef(sensitivity);
  const invertRef = useRef(invertY);
  const shareRef = useRef(curveShareCode);

  stickRef.current = rightStick;
  curveRef.current = activeCurve;
  sensRef.current = sensitivity;
  invertRef.current = invertY;
  shareRef.current = curveShareCode;

  const [hud, setHud] = useState({
    remainingSec: durationSeconds,
    totPercent: 0,
    avgErrorPx: 0,
    longestHoldSec: 0,
    slipsPerMin: 0,
    overshoots: 0,
  });

  useEffect(() => {
    if (!running) {
      setHud((h) => ({ ...h, remainingSec: durationSeconds }));
    }
  }, [durationSeconds, running]);

  useEffect(() => {
    const canvas = canvasRef.current;
    if (!canvas) return;
    const dpr = window.devicePixelRatio || 1;
    canvas.width = ARENA_W * dpr;
    canvas.height = ARENA_H * dpr;
    const ctx = canvas.getContext('2d');
    if (!ctx) return;

    let rafId = 0;
    let lastTs = performance.now();
    let elapsed = 0;

    // Crosshair & Target kinematics
    let cx = ARENA_W / 2;
    let cy = ARENA_H / 2;
    let tx = ARENA_W / 2;
    let ty = ARENA_H / 2;
    let strafeDir = 1;
    let nextStrafeFlip = 0.9;
    let microTimer = 0;
    let microLockSec = 0;

    // Trail history
    const trail: Array<{ x: number; y: number }> = [];

    // Metrics
    let samples = 0;
    let onTargetSamples = 0;
    let errorSum = 0;
    let currentHoldSec = 0;
    let longestHoldSec = 0;
    let wasOnTarget = false;
    let slips = 0;
    let overshoots = 0;
    let prevSignX = 0;
    let lastHudUpdate = 0;

    const pickMicroTarget = () => {
      const angle = Math.random() * Math.PI * 2;
      const dist = 70 + Math.random() * 140;
      tx = Math.max(90, Math.min(ARENA_W - 90, ARENA_W / 2 + Math.cos(angle) * dist));
      ty = Math.max(70, Math.min(ARENA_H - 70, ARENA_H / 2 + Math.sin(angle) * (dist * 0.55)));
      microTimer = 0;
      microLockSec = 0;
    };

    if (drillMode === 'MicroFlick') {
      pickMicroTarget();
    }

    const renderFrame = (now: number) => {
      const dt = Math.min(0.05, Math.max(0.001, (now - lastTs) / 1000));
      lastTs = now;

      // Update crosshair position via active right-stick curve
      const transformed = transformStick(stickRef.current.x, stickRef.current.y, curveRef.current);
      const maxSpeedPx = 220 + sensRef.current * 95;
      cx += transformed.outX * maxSpeedPx * dt;
      cy += (invertRef.current ? transformed.outY : -transformed.outY) * maxSpeedPx * dt;
      cx = Math.max(16, Math.min(ARENA_W - 16, cx));
      cy = Math.max(16, Math.min(ARENA_H - 16, cy));

      trail.push({ x: cx, y: cy });
      if (trail.length > 26) trail.shift();

      if (running) {
        elapsed += dt;

        // Target motion per drill
        if (drillMode === 'SmoothTrack') {
          tx = ARENA_W / 2 + Math.sin(elapsed * 1.45) * 280 + Math.sin(elapsed * 0.62) * 55;
          ty = ARENA_H / 2 + Math.sin(elapsed * 2.1) * 78;
        } else if (drillMode === 'ReactiveStrafe') {
          nextStrafeFlip -= dt;
          if (nextStrafeFlip <= 0) {
            strafeDir *= -1;
            nextStrafeFlip = 0.55 + Math.random() * 1.15;
          }
          tx += strafeDir * 290 * dt;
          if (tx < 85) {
            tx = 85;
            strafeDir = 1;
          } else if (tx > ARENA_W - 85) {
            tx = ARENA_W - 85;
            strafeDir = -1;
          }
          ty = ARENA_H / 2 + Math.sin(elapsed * 1.2) * 32;
        } else {
          microTimer += dt;
        }

        const dx = cx - tx;
        const dy = cy - ty;
        const dist = Math.hypot(dx, dy);
        const onTarget = dist <= TARGET_RADIUS;

        samples++;
        errorSum += dist;

        if (onTarget) {
          onTargetSamples++;
          currentHoldSec += dt;
          if (currentHoldSec > longestHoldSec) longestHoldSec = currentHoldSec;
          if (drillMode === 'MicroFlick') {
            microLockSec += dt;
            if (microLockSec >= 0.35) pickMicroTarget();
          }
        } else {
          if (wasOnTarget && currentHoldSec >= 0.08) {
            slips++;
          }
          currentHoldSec = 0;
          if (drillMode === 'MicroFlick' && microTimer >= 1.75) {
            pickMicroTarget();
          }
        }
        wasOnTarget = onTarget;

        // Overshoot detection: rapid sign flip past center outside target radius
        const signX = Math.abs(dx) > TARGET_RADIUS * 0.6 ? Math.sign(dx) : 0;
        if (signX !== 0 && prevSignX !== 0 && signX !== prevSignX) {
          overshoots++;
        }
        if (signX !== 0) prevSignX = signX;

        if (now - lastHudUpdate > 90) {
          lastHudUpdate = now;
          const elapsedMin = Math.max(elapsed / 60, 0.05);
          setHud({
            remainingSec: Math.max(0, durationSeconds - elapsed),
            totPercent: samples > 0 ? (onTargetSamples / samples) * 100 : 0,
            avgErrorPx: samples > 0 ? errorSum / samples : 0,
            longestHoldSec,
            slipsPerMin: slips / elapsedMin,
            overshoots,
          });
        }

        if (elapsed >= durationSeconds) {
          const elapsedMin = Math.max(elapsed / 60, 0.01);
          const record: AimSessionRecord = {
            id: '',
            completedUtc: new Date().toISOString(),
            drillMode,
            durationSeconds,
            curveName: curveRef.current.name,
            curveShareCode: shareRef.current,
            sensitivity: sensRef.current,
            timeOnTargetPercent: samples > 0 ? (onTargetSamples / samples) * 100 : 0,
            averageErrorPx: samples > 0 ? errorSum / samples : 0,
            longestHoldSeconds: longestHoldSec,
            slipsPerMinute: slips / elapsedMin,
            overshootCount: overshoots,
            sampleCount: samples,
          };
          onComplete(record);
          onStop();
          return;
        }
      }

      // Draw studio arena
      ctx.save();
      ctx.scale(dpr, dpr);
      ctx.clearRect(0, 0, ARENA_W, ARENA_H);

      const styles = getComputedStyle(document.documentElement);
      const bg = styles.getPropertyValue('--bg-surface-2').trim() || '#181C24';
      const grid = styles.getPropertyValue('--grid-line').trim() || 'rgba(255,255,255,0.06)';
      const cyan = styles.getPropertyValue('--accent-primary').trim() || '#38BDF8';
      const crimson = styles.getPropertyValue('--accent-secondary').trim() || '#F43F5E';
      const ok = styles.getPropertyValue('--status-ok').trim() || '#10B981';

      ctx.fillStyle = bg;
      ctx.fillRect(0, 0, ARENA_W, ARENA_H);

      // Precision 50px studio grid
      ctx.strokeStyle = grid;
      ctx.lineWidth = 1;
      ctx.beginPath();
      for (let x = 50; x < ARENA_W; x += 50) {
        ctx.moveTo(x, 0);
        ctx.lineTo(x, ARENA_H);
      }
      for (let y = 50; y < ARENA_H; y += 50) {
        ctx.moveTo(0, y);
        ctx.lineTo(ARENA_W, y);
      }
      ctx.stroke();

      // Target circle
      const distNow = Math.hypot(cx - tx, cy - ty);
      const locked = distNow <= TARGET_RADIUS;
      ctx.beginPath();
      ctx.arc(tx, ty, TARGET_RADIUS, 0, Math.PI * 2);
      ctx.fillStyle = locked ? 'rgba(16, 185, 129, 0.22)' : 'rgba(244, 63, 94, 0.14)';
      ctx.fill();
      ctx.strokeStyle = locked ? ok : crimson;
      ctx.lineWidth = 2.2;
      ctx.stroke();

      // Target inner core
      ctx.beginPath();
      ctx.arc(tx, ty, 4, 0, Math.PI * 2);
      ctx.fillStyle = locked ? ok : crimson;
      ctx.fill();

      // Crosshair trail
      if (trail.length > 2) {
        ctx.beginPath();
        trail.forEach((p, idx) => {
          if (idx === 0) ctx.moveTo(p.x, p.y);
          else ctx.lineTo(p.x, p.y);
        });
        ctx.strokeStyle = cyan;
        ctx.globalAlpha = 0.35;
        ctx.lineWidth = 1.6;
        ctx.stroke();
        ctx.globalAlpha = 1;
      }

      // Crosshair reticle
      ctx.strokeStyle = cyan;
      ctx.lineWidth = 2;
      ctx.beginPath();
      ctx.moveTo(cx - 11, cy);
      ctx.lineTo(cx - 4, cy);
      ctx.moveTo(cx + 4, cy);
      ctx.lineTo(cx + 11, cy);
      ctx.moveTo(cx, cy - 11);
      ctx.lineTo(cx, cy - 4);
      ctx.moveTo(cx, cy + 4);
      ctx.lineTo(cx, cy + 11);
      ctx.stroke();

      ctx.beginPath();
      ctx.arc(cx, cy, 2.2, 0, Math.PI * 2);
      ctx.fillStyle = cyan;
      ctx.fill();

      // Top progress bar when running
      if (running) {
        const pct = Math.min(1, elapsed / durationSeconds);
        ctx.fillStyle = 'rgba(56, 189, 248, 0.2)';
        ctx.fillRect(0, 0, ARENA_W, 4);
        ctx.fillStyle = cyan;
        ctx.fillRect(0, 0, ARENA_W * pct, 4);
      }

      ctx.restore();
      rafId = requestAnimationFrame(renderFrame);
    };

    rafId = requestAnimationFrame(renderFrame);
    return () => cancelAnimationFrame(rafId);
  }, [running, drillMode, durationSeconds, onComplete, onStop]);

  return (
    <div>
      <div className="kpi-grid" style={{ marginBottom: 12 }}>
        <div className="panel" style={{ padding: '12px 14px' }}>
          <div className="kpi-label">Restzeit</div>
          <div className="kpi-val mono" style={{ fontSize: 22 }}>{hud.remainingSec.toFixed(1)} s</div>
        </div>
        <div className="panel" style={{ padding: '12px 14px' }}>
          <div className="kpi-label">Time on Target</div>
          <div className="kpi-val mono" style={{ fontSize: 22, color: 'var(--status-ok)' }}>{hud.totPercent.toFixed(1)} %</div>
        </div>
        <div className="panel" style={{ padding: '12px 14px' }}>
          <div className="kpi-label">Ø Abweichung</div>
          <div className="kpi-val mono" style={{ fontSize: 22, color: 'var(--accent-primary)' }}>{hud.avgErrorPx.toFixed(1)} px</div>
        </div>
        <div className="panel" style={{ padding: '12px 14px' }}>
          <div className="kpi-label">Längster Hold / Slips</div>
          <div className="kpi-val mono" style={{ fontSize: 20 }}>
            {hud.longestHoldSec.toFixed(2)}s · {hud.slipsPerMin.toFixed(0)}/m
          </div>
        </div>
      </div>

      <div style={{ borderRadius: 10, overflow: 'hidden', border: '1px solid var(--border-strong)' }}>
        <canvas ref={canvasRef} style={{ width: '100%', height: 'auto', display: 'block' }} />
      </div>
    </div>
  );
}
