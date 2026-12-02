import { useEffect, useRef } from 'react';
import type { PollingBenchmarkResult } from '../types/ipc';

interface Props {
  result: PollingBenchmarkResult | null;
}

export function PollingChart({ result }: Props) {
  const canvasRef = useRef<HTMLCanvasElement | null>(null);

  useEffect(() => {
    const canvas = canvasRef.current;
    if (!canvas) return;
    const W = 780;
    const H = 200;
    const dpr = window.devicePixelRatio || 1;
    canvas.width = W * dpr;
    canvas.height = H * dpr;
    const ctx = canvas.getContext('2d');
    if (!ctx) return;

    ctx.scale(dpr, dpr);
    ctx.clearRect(0, 0, W, H);

    const styles = getComputedStyle(document.documentElement);
    const bgPlot = styles.getPropertyValue('--bg-surface-2').trim() || '#181C24';
    const borderCol = styles.getPropertyValue('--border-subtle').trim() || 'rgba(255,255,255,0.1)';
    const textMuted = styles.getPropertyValue('--text-muted').trim() || '#667085';
    const cyan = styles.getPropertyValue('--accent-primary').trim() || '#38BDF8';
    const warn = styles.getPropertyValue('--status-warn').trim() || '#F59E0B';

    ctx.fillStyle = bgPlot;
    ctx.strokeStyle = borderCol;
    ctx.beginPath();
    ctx.roundRect(0, 0, W, H, 8);
    ctx.fill();
    ctx.stroke();

    if (!result || result.timelineSamplesMs.length < 2) {
      ctx.fillStyle = textMuted;
      ctx.font = '13px Inter, Segoe UI, sans-serif';
      ctx.textAlign = 'center';
      ctx.fillText('Starte eine Messung und bewege einen Stick im Kreis, um Paket Intervalle aufzuzeichnen.', W / 2, H / 2);
      return;
    }

    const samples = result.timelineSamplesMs;
    const maxY = Math.max(result.p99IntervalMs * 1.4, result.averageIntervalMs * 2.0, 0.25);
    const padL = 56;
    const padR = 16;
    const padT = 18;
    const padB = 26;
    const plotW = W - padL - padR;
    const plotH = H - padT - padB;

    // Average reference dashed line
    const avgY = padT + plotH - Math.min(1, result.averageIntervalMs / maxY) * plotH;
    ctx.save();
    ctx.setLineDash([4, 4]);
    ctx.strokeStyle = warn;
    ctx.globalAlpha = 0.7;
    ctx.beginPath();
    ctx.moveTo(padL, avgY);
    ctx.lineTo(W - padR, avgY);
    ctx.stroke();
    ctx.restore();

    // Timeline polyline
    ctx.beginPath();
    samples.forEach((ms, i) => {
      const x = padL + (i / (samples.length - 1)) * plotW;
      const y = padT + plotH - Math.min(1, ms / maxY) * plotH;
      if (i === 0) ctx.moveTo(x, y);
      else ctx.lineTo(x, y);
    });
    ctx.strokeStyle = cyan;
    ctx.lineWidth = 2;
    ctx.stroke();

    // Labels
    ctx.fillStyle = textMuted;
    ctx.font = '11px JetBrains Mono, Consolas, monospace';
    ctx.textAlign = 'left';
    ctx.fillText(`${maxY.toFixed(2)} ms`, 8, padT + 6);
    ctx.fillText(`Ø ${result.averageIntervalMs.toFixed(3)} ms`, 8, avgY + 4);
    ctx.fillText('0.00 ms', 8, padT + plotH);
  }, [result]);

  return <canvas ref={canvasRef} style={{ width: '100%', height: 'auto', display: 'block' }} />;
}
