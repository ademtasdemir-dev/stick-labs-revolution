import { useCallback, useEffect, useMemo, useState } from 'react';
import { CurveCanvas } from './components/CurveCanvas';
import { PollingChart } from './components/PollingChart';
import { StickOscilloscope } from './components/StickOscilloscope';
import { type Lang, translations } from './i18n/translations';
import { invokeHost, isWebViewHost, subscribeHostEvent } from './services/bridge';
import type {
  BenchmarkProgress,
  BootstrapData,
  CircularityAuditSnapshot,
  ControllerDeviceInfo,
  ControllerProfile,
  ControllerStateFrame,
  HardwareAuditReport,
  PollingBenchmarkResult,
  ProfileDiffItem,
  StickCurveConfig,
  TelemetryTickPayload,
} from './types/ipc';

type NavView = 'live' | 'polling' | 'curves' | 'deadzones' | 'profiles' | 'overlay' | 'audit';

const ALL_BUTTONS = ['A', 'B', 'X', 'Y', 'LB', 'RB', 'LS', 'RS', 'DPAD_UP', 'DPAD_DOWN', 'DPAD_LEFT', 'DPAD_RIGHT', 'BACK', 'START'];

const DEFAULT_LEFT_CURVE: StickCurveConfig = {
  name: 'Linear Pro',
  points: [
    { x: 0, y: 0 },
    { x: 25, y: 25 },
    { x: 50, y: 50 },
    { x: 75, y: 75 },
    { x: 100, y: 100 },
  ],
  innerDeadzone: 2.0,
  outerDeadzone: 99.0,
  antiDeadzone: 0.0,
  useCubicSpline: false,
};

const DEFAULT_RIGHT_CURVE: StickCurveConfig = {
  name: 'Dynamic S2',
  points: [
    { x: 0, y: 0 },
    { x: 22, y: 14 },
    { x: 50, y: 54 },
    { x: 76, y: 84 },
    { x: 100, y: 100 },
  ],
  innerDeadzone: 2.5,
  outerDeadzone: 98.5,
  antiDeadzone: 0.0,
  useCubicSpline: true,
};

const IDLE_FRAME: ControllerStateFrame = {
  timestampTicks: 0,
  deviceId: 'none',
  inputSource: 'Wartet auf Controller',
  leftStick: { x: 0, y: 0, magnitude: 0, angleDeg: 0, rawX: 0, rawY: 0 },
  rightStick: { x: 0, y: 0, magnitude: 0, angleDeg: 0, rawX: 0, rawY: 0 },
  leftTrigger: 0,
  rightTrigger: 0,
  buttonsMask: 0,
  activeButtons: [],
  livePollingHz: 0,
  liveIntervalMs: 0,
  liveP99IntervalMs: 0,
};

const IDLE_CIRC: CircularityAuditSnapshot = {
  leftErrorPercent: 0,
  rightErrorPercent: 0,
  leftSectorsCovered: 0,
  rightSectorsCovered: 0,
  leftRestDriftPercent: 0,
  rightRestDriftPercent: 0,
  recommendedLeftDeadzone: 2.0,
  recommendedRightDeadzone: 2.0,
  leftSectorMaxRadius: [],
  rightSectorMaxRadius: [],
};

export function App() {
  const [theme, setTheme] = useState<'dark' | 'light'>('dark');
  const [lang, setLang] = useState<Lang>('de');
  const [view, setView] = useState<NavView>('live');
  const [toast, setToast] = useState<string | null>(null);

  const [appVersion, setAppVersion] = useState('0.1.0');
  const [devices, setDevices] = useState<ControllerDeviceInfo[]>([]);
  const [selectedDeviceId, setSelectedDeviceId] = useState<string | null>(null);
  const [presets, setPresets] = useState<StickCurveConfig[]>([DEFAULT_LEFT_CURVE, DEFAULT_RIGHT_CURVE]);
  const [profiles, setProfiles] = useState<ControllerProfile[]>([]);
  const [frame, setFrame] = useState<ControllerStateFrame>(IDLE_FRAME);
  const [circularity, setCircularity] = useState<CircularityAuditSnapshot>(IDLE_CIRC);

  const [leftCurve, setLeftCurve] = useState<StickCurveConfig>(DEFAULT_LEFT_CURVE);
  const [rightCurve, setRightCurve] = useState<StickCurveConfig>(DEFAULT_RIGHT_CURVE);
  const [ltThreshold, setLtThreshold] = useState(12);
  const [rtThreshold, setRtThreshold] = useState(10);
  const [curveSide, setCurveSide] = useState<'left' | 'right'>('right');
  const [showGhost, setShowGhost] = useState(true);
  const [shareCodeOut, setShareCodeOut] = useState('');
  const [shareCodeIn, setShareCodeIn] = useState('');

  const [benchDuration, setBenchDuration] = useState(10);
  const [benchProgress, setBenchProgress] = useState<BenchmarkProgress | null>(null);
  const [benchResult, setBenchResult] = useState<PollingBenchmarkResult | null>(null);

  const [overlayState, setOverlayState] = useState({ isRunning: false, url: 'http://127.0.0.1:47890/overlay' });
  const [auditReport, setAuditReport] = useState<HardwareAuditReport | null>(null);

  const [profileName, setProfileName] = useState('Mein Setup 8K');
  const [diffA, setDiffA] = useState('');
  const [diffB, setDiffB] = useState('');
  const [diffItems, setDiffItems] = useState<ProfileDiffItem[]>([]);

  const t = translations[lang];

  const notify = useCallback((msg: string) => {
    setToast(msg);
    window.setTimeout(() => setToast((cur) => (cur === msg ? null : cur)), 3400);
  }, []);

  useEffect(() => {
    document.documentElement.setAttribute('data-theme', theme);
  }, [theme]);

  useEffect(() => {
    if (!isWebViewHost()) return;

    invokeHost<BootstrapData>('getBootstrap')
      .then((data) => {
        setAppVersion(data.appVersion);
        setDevices(data.devices);
        setSelectedDeviceId(data.selectedDeviceId);
        if (data.presets.length > 0) setPresets(data.presets);
        setProfiles(data.profiles);
        if (data.profiles.length >= 2) {
          setDiffA(data.profiles[0].id);
          setDiffB(data.profiles[1].id);
        }
        setCircularity(data.circularity);
        if (data.lastBenchmark) setBenchResult(data.lastBenchmark);
        setOverlayState(data.overlay);
      })
      .catch((err) => notify(err.message));

    const u1 = subscribeHostEvent<TelemetryTickPayload>('telemetryTick', (tick) => {
      setFrame(tick.frame);
      setCircularity(tick.circularity);
      setBenchProgress(tick.benchmarkProgress);
    });
    const u2 = subscribeHostEvent<PollingBenchmarkResult>('benchmarkCompleted', (res) => {
      setBenchResult(res);
      setBenchProgress(null);
      notify(`Benchmark abgeschlossen: Ø ${res.averageHz} Hz (${res.sampleCount} Pakete)`);
    });
    const u3 = subscribeHostEvent<{ devices: ControllerDeviceInfo[] }>('devicesChanged', (ev) => {
      setDevices(ev.devices);
      notify(`Geräteliste aktualisiert (${ev.devices.length} erkannt)`);
    });

    return () => {
      u1();
      u2();
      u3();
    };
  }, [notify]);

  const activeDevice = useMemo(
    () => devices.find((d) => d.id === selectedDeviceId) ?? devices[0] ?? null,
    [devices, selectedDeviceId]
  );

  const activeCurve = curveSide === 'left' ? leftCurve : rightCurve;
  const setActiveCurve = (next: StickCurveConfig) => {
    if (curveSide === 'left') setLeftCurve(next);
    else setRightCurve(next);
  };

  useEffect(() => {
    if (!isWebViewHost()) return;
    invokeHost<{ code: string }>('encodeShareCode', {
      curve: activeCurve,
      side: curveSide === 'left' ? 'L' : 'R',
    })
      .then((res) => setShareCodeOut(res.code))
      .catch(() => {});
  }, [activeCurve, curveSide]);

  const handleRefreshDevices = async () => {
    try {
      const res = await invokeHost<{ devices: ControllerDeviceInfo[]; selectedDeviceId: string | null }>('refreshDevices');
      setDevices(res.devices);
      setSelectedDeviceId(res.selectedDeviceId);
      notify(`${res.devices.length} Controller gefunden.`);
    } catch (e) {
      notify((e as Error).message);
    }
  };

  const handleSelectDevice = async (deviceId: string) => {
    try {
      await invokeHost('selectDevice', { deviceId });
      setSelectedDeviceId(deviceId);
      setAuditReport(null);
    } catch (e) {
      notify((e as Error).message);
    }
  };

  const handleStartBench = async () => {
    try {
      await invokeHost('startBenchmark', { durationSeconds: benchDuration });
      notify(`Messung über ${benchDuration} Sekunden gestartet. Stick gleichmäßig bewegen.`);
    } catch (e) {
      notify((e as Error).message);
    }
  };

  const handleStopBench = async () => {
    try {
      const res = await invokeHost<PollingBenchmarkResult>('stopBenchmark');
      setBenchResult(res);
      setBenchProgress(null);
    } catch (e) {
      notify((e as Error).message);
    }
  };

  const handleExportBench = async (format: 'csv' | 'json') => {
    try {
      const res = await invokeHost<{ path: string }>('exportBenchmark', { format });
      notify(`Bericht gespeichert: ${res.path}`);
    } catch (e) {
      notify((e as Error).message);
    }
  };

  const handleResetCirc = async () => {
    try {
      const snap = await invokeHost<CircularityAuditSnapshot>('resetCircularity');
      setCircularity(snap);
      notify('Circularity und Drift Zähler zurückgesetzt.');
    } catch (e) {
      notify((e as Error).message);
    }
  };

  const handleImportShareCode = async () => {
    try {
      const res = await invokeHost<{ curve: StickCurveConfig }>('decodeShareCode', { code: shareCodeIn });
      setActiveCurve(res.curve);
      setShareCodeIn('');
      notify(`Share Code geladen: ${res.curve.name}`);
    } catch (e) {
      notify((e as Error).message);
    }
  };

  const handleSaveProfile = async () => {
    try {
      const payload: ControllerProfile = {
        schemaVersion: 1,
        id: '',
        name: profileName.trim() || 'Neues Profil',
        deviceHint: activeDevice?.name ?? 'Universal',
        tags: [activeDevice ? `${activeDevice.capabilities.maxPollingRateHz}Hz` : 'Universal', rightCurve.name],
        createdUtc: new Date().toISOString(),
        updatedUtc: new Date().toISOString(),
        leftCurve,
        rightCurve,
        leftTriggerThreshold: ltThreshold,
        rightTriggerThreshold: rtThreshold,
        targetPollingHz: activeDevice?.capabilities.maxPollingRateHz ?? 1000,
        notes: 'Erstellt in STICK LABS REVOLUTION',
        isAutoBackup: false,
      };
      const res = await invokeHost<{ profiles: ControllerProfile[] }>('saveProfile', payload);
      setProfiles(res.profiles);
      notify(`Profil "${payload.name}" atomar im Tresor gespeichert.`);
    } catch (e) {
      notify((e as Error).message);
    }
  };

  const handleLoadProfile = (p: ControllerProfile) => {
    setLeftCurve(p.leftCurve);
    setRightCurve(p.rightCurve);
    setLtThreshold(p.leftTriggerThreshold);
    setRtThreshold(p.rightTriggerThreshold);
    setProfileName(p.name);
    notify(`Profil "${p.name}" geladen.`);
  };

  const handleDeleteProfile = async (id: string) => {
    try {
      const res = await invokeHost<{ profiles: ControllerProfile[] }>('deleteProfile', { id });
      setProfiles(res.profiles);
      notify('Profil entfernt.');
    } catch (e) {
      notify((e as Error).message);
    }
  };

  const handleDiffProfiles = async () => {
    if (!diffA || !diffB) return;
    try {
      const res = await invokeHost<{ diffs: ProfileDiffItem[] }>('diffProfiles', { idA: diffA, idB: diffB });
      setDiffItems(res.diffs);
    } catch (e) {
      notify((e as Error).message);
    }
  };

  const handleToggleOverlay = async (enable: boolean) => {
    try {
      const res = await invokeHost<{ isRunning: boolean; url: string }>('toggleOverlayServer', { enable });
      setOverlayState(res);
      notify(res.isRunning ? `OBS Overlay Server aktiv auf ${res.url}` : 'OBS Overlay Server gestoppt.');
    } catch (e) {
      notify((e as Error).message);
    }
  };

  const handleRunAudit = async () => {
    try {
      const rep = await invokeHost<HardwareAuditReport>('runHardwareAudit');
      setAuditReport(rep);
      notify('Read Only Hardware Audit abgeschlossen.');
    } catch (e) {
      notify((e as Error).message);
    }
  };

  const activeSet = useMemo(() => new Set(frame.activeButtons), [frame.activeButtons]);

  return (
    <div className="shell">
      <header className="topbar">
        <div className="tb-brand">
          <span className="tb-dot" />
          <span>STICK LABS REVOLUTION</span>
          <span className="tb-ver mono">v{appVersion}</span>
        </div>

        <div className="tb-center">
          <div className="device-pill">
            <span className={`pill-dot ${activeDevice ? '' : 'off'}`} />
            {devices.length > 1 ? (
              <select
                className="select-input"
                style={{ width: 'auto', padding: '2px 8px', border: 'none', background: 'transparent' }}
                value={activeDevice?.id ?? ''}
                onChange={(e) => handleSelectDevice(e.target.value)}
              >
                {devices.map((d) => (
                  <option key={d.id} value={d.id}>
                    {d.name}
                  </option>
                ))}
              </select>
            ) : (
              <strong>{activeDevice ? activeDevice.name : t.noDevice}</strong>
            )}
            {activeDevice && (
              <>
                <span style={{ color: 'var(--text-muted)' }}>·</span>
                <span className="mono" style={{ fontSize: 11.5 }}>
                  {activeDevice.vidHex}/{activeDevice.pidHex}
                </span>
                <span className={`badge ${activeDevice.capabilities.hasVendorHidChannel ? 'badge-ok' : 'badge-cyan'} mono`}>
                  {activeDevice.capabilities.hasVendorHidChannel ? 'VENDOR HID' : 'UNIVERSAL'}
                </span>
              </>
            )}
          </div>
        </div>

        <div className="tb-actions">
          <button className="btn" onClick={handleRefreshDevices} type="button">
            {t.refreshDevices}
          </button>
          <button className="btn mono" onClick={() => setLang(lang === 'de' ? 'en' : 'de')} type="button">
            {lang.toUpperCase()}
          </button>
          <button className="btn" onClick={() => setTheme(theme === 'dark' ? 'light' : 'dark')} type="button">
            {theme === 'dark' ? 'Light' : 'Dark'}
          </button>
        </div>
      </header>

      <div className="body-grid">
        <aside className="sidebar">
          <div>
            <div className="nav-group">
              <div className="nav-label">{t.groupAnalyse}</div>
              <button className={`nav-btn ${view === 'live' ? 'active' : ''}`} onClick={() => setView('live')} type="button">
                <svg viewBox="0 0 24 24"><circle cx="12" cy="12" r="9" /><circle cx="12" cy="12" r="2" /><path d="M12 3v3M12 18v3M3 12h3M18 12h3" /></svg>
                {t.navLive}
              </button>
              <button className={`nav-btn ${view === 'polling' ? 'active' : ''}`} onClick={() => setView('polling')} type="button">
                <svg viewBox="0 0 24 24"><polyline points="22 12 18 12 15 20 9 4 6 12 2 12" /></svg>
                {t.navPolling}
              </button>
            </div>

            <div className="nav-group">
              <div className="nav-label">{t.groupTuning}</div>
              <button className={`nav-btn ${view === 'curves' ? 'active' : ''}`} onClick={() => setView('curves')} type="button">
                <svg viewBox="0 0 24 24"><path d="M3 20C8 20 10 8 21 4" /><circle cx="11" cy="12" r="2" /><circle cx="21" cy="4" r="2" /></svg>
                {t.navCurves}
              </button>
              <button className={`nav-btn ${view === 'deadzones' ? 'active' : ''}`} onClick={() => setView('deadzones')} type="button">
                <svg viewBox="0 0 24 24"><circle cx="12" cy="12" r="9" /><circle cx="12" cy="12" r="5" /><circle cx="12" cy="12" r="1.5" /></svg>
                {t.navDeadzones}
              </button>
            </div>

            <div className="nav-group">
              <div className="nav-label">{t.groupSystem}</div>
              <button className={`nav-btn ${view === 'profiles' ? 'active' : ''}`} onClick={() => setView('profiles')} type="button">
                <svg viewBox="0 0 24 24"><path d="M4 6h16M4 12h16M4 18h10" /></svg>
                {t.navProfiles}
              </button>
              <button className={`nav-btn ${view === 'overlay' ? 'active' : ''}`} onClick={() => setView('overlay')} type="button">
                <svg viewBox="0 0 24 24"><rect x="3" y="4" width="18" height="14" rx="2" /><path d="M8 21h8M12 18v3" /></svg>
                {t.navOverlay}
              </button>
              <button className={`nav-btn ${view === 'audit' ? 'active' : ''}`} onClick={() => setView('audit')} type="button">
                <svg viewBox="0 0 24 24"><path d="M12 2l7 4v6c0 5-3.5 9-7 10-3.5-1-7-5-7-10V6l7-4z" /></svg>
                {t.navAudit}
              </button>
            </div>
          </div>

          <div className="sidebar-foot mono">
            <span>Quelle: {frame.inputSource}</span>
            <span>{t.footerZeroLoad}</span>
          </div>
        </aside>

        <main className="main-scroll">
          {/* VIEW 1: LIVE TELEMETRY */}
          {view === 'live' && (
            <>
              <div className="view-head">
                <div>
                  <h1>{t.liveTitle}</h1>
                  <p>{t.liveSub}</p>
                </div>
                <button className="btn" onClick={handleResetCirc} type="button">
                  {t.resetCirc}
                </button>
              </div>

              <div className="kpi-grid">
                <div className="panel">
                  <div className="kpi-label">Live Polling Rate</div>
                  <div className="kpi-val mono" style={{ color: 'var(--accent-primary)' }}>
                    {frame.livePollingHz > 0 ? `${Math.round(frame.livePollingHz)} Hz` : '0 Hz'}
                  </div>
                  <div className="kpi-sub mono">
                    Ø {frame.liveIntervalMs.toFixed(3)} ms · 1% {frame.liveP99IntervalMs.toFixed(3)} ms
                  </div>
                </div>
                <div className="panel">
                  <div className="kpi-label">Ruhedrift (L / R)</div>
                  <div className="kpi-val mono">
                    {circularity.leftRestDriftPercent.toFixed(1)}% / {circularity.rightRestDriftPercent.toFixed(1)}%
                  </div>
                  <div className="kpi-sub">
                    Empfehlung: {circularity.recommendedLeftDeadzone.toFixed(1)}% / {circularity.recommendedRightDeadzone.toFixed(1)}%
                  </div>
                </div>
                <div className="panel">
                  <div className="kpi-label">Circularity Error (L / R)</div>
                  <div className="kpi-val mono" style={{ color: 'var(--status-ok)' }}>
                    {circularity.leftErrorPercent.toFixed(2)}% / {circularity.rightErrorPercent.toFixed(2)}%
                  </div>
                  <div className="kpi-sub mono">
                    Sektoren: {circularity.leftSectorsCovered}/72 · {circularity.rightSectorsCovered}/72
                  </div>
                </div>
                <div className="panel">
                  <div className="kpi-label">Adapter Status</div>
                  <div className="kpi-val mono" style={{ fontSize: 17, marginTop: 4 }}>
                    {activeDevice?.capabilities.adapterName ?? 'Kein Gerät'}
                  </div>
                  <div className="kpi-sub">{activeDevice?.capabilities.statusSummary ?? 'Controller per USB verbinden'}</div>
                </div>
              </div>

              <div className="grid-2" style={{ marginBottom: 16 }}>
                <div className="panel">
                  <div className="panel-head">
                    <span className="panel-title">{t.leftStick} · 16 Bit Oszilloskop</span>
                    <span className="badge badge-cyan mono">
                      X {frame.leftStick.x.toFixed(3)} · Y {frame.leftStick.y.toFixed(3)}
                    </span>
                  </div>
                  <div style={{ display: 'flex', alignItems: 'center', gap: 18 }}>
                    <StickOscilloscope
                      stick={frame.leftStick}
                      curve={leftCurve}
                      accentColor="#38BDF8"
                      accentSoft="rgba(56,189,248,0.14)"
                      sectors={circularity.leftSectorMaxRadius}
                    />
                    <div className="metric-list mono" style={{ flex: 1 }}>
                      <div className="metric-row"><span>Rohwerte (16 Bit)</span><strong>{frame.leftStick.rawX} / {frame.leftStick.rawY}</strong></div>
                      <div className="metric-row"><span>Auslenkung</span><strong>{(frame.leftStick.magnitude * 100).toFixed(1)} %</strong></div>
                      <div className="metric-row"><span>Winkel</span><strong>{frame.leftStick.angleDeg.toFixed(1)}°</strong></div>
                      <div className="metric-row"><span>Aktive Kurve</span><strong>{leftCurve.name}</strong></div>
                    </div>
                  </div>
                </div>

                <div className="panel">
                  <div className="panel-head">
                    <span className="panel-title">{t.rightStick} · 16 Bit Oszilloskop</span>
                    <span className="badge badge-red mono">
                      X {frame.rightStick.x.toFixed(3)} · Y {frame.rightStick.y.toFixed(3)}
                    </span>
                  </div>
                  <div style={{ display: 'flex', alignItems: 'center', gap: 18 }}>
                    <StickOscilloscope
                      stick={frame.rightStick}
                      curve={rightCurve}
                      accentColor="#F43F5E"
                      accentSoft="rgba(244,63,94,0.14)"
                      sectors={circularity.rightSectorMaxRadius}
                    />
                    <div className="metric-list mono" style={{ flex: 1 }}>
                      <div className="metric-row"><span>Rohwerte (16 Bit)</span><strong>{frame.rightStick.rawX} / {frame.rightStick.rawY}</strong></div>
                      <div className="metric-row"><span>Auslenkung</span><strong>{(frame.rightStick.magnitude * 100).toFixed(1)} %</strong></div>
                      <div className="metric-row"><span>Winkel</span><strong>{frame.rightStick.angleDeg.toFixed(1)}°</strong></div>
                      <div className="metric-row"><span>Aktive Kurve</span><strong>{rightCurve.name}</strong></div>
                    </div>
                  </div>
                </div>
              </div>

              <div className="grid-2">
                <div className="panel">
                  <div className="panel-head">
                    <span className="panel-title">Analog Trigger (LT / RT)</span>
                    <span className="mono" style={{ fontSize: 12 }}>
                      LT {frame.leftTrigger.toFixed(0)}% · RT {frame.rightTrigger.toFixed(0)}%
                    </span>
                  </div>
                  <div style={{ marginBottom: 12 }}>
                    <div className="slider-head"><span>Linker Trigger (Schwelle {ltThreshold}%)</span><strong className="mono">{frame.leftTrigger.toFixed(1)} %</strong></div>
                    <div className="bar-track">
                      <div className="bar-fill" style={{ width: `${frame.leftTrigger}%` }} />
                      <div className="bar-marker" style={{ left: `${ltThreshold}%` }} />
                    </div>
                  </div>
                  <div>
                    <div className="slider-head"><span>Rechter Trigger (Schwelle {rtThreshold}%)</span><strong className="mono">{frame.rightTrigger.toFixed(1)} %</strong></div>
                    <div className="bar-track">
                      <div className="bar-fill red" style={{ width: `${frame.rightTrigger}%` }} />
                      <div className="bar-marker" style={{ left: `${rtThreshold}%` }} />
                    </div>
                  </div>
                </div>

                <div className="panel">
                  <div className="panel-head">
                    <span className="panel-title">Live Tastenmatrix</span>
                    <span className="badge badge-cyan mono">{frame.activeButtons.length} aktiv</span>
                  </div>
                  <div className="btn-matrix">
                    {ALL_BUTTONS.map((b) => (
                      <span key={b} className={`btn-chip ${activeSet.has(b) ? 'lit' : ''}`}>
                        {b}
                      </span>
                    ))}
                  </div>
                </div>
              </div>
            </>
          )}

          {/* VIEW 2: POLLING BENCHMARK */}
          {view === 'polling' && (
            <>
              <div className="view-head">
                <div>
                  <h1>{t.pollingTitle}</h1>
                  <p>{t.pollingSub}</p>
                </div>
                <div style={{ display: 'flex', gap: 10, alignItems: 'center' }}>
                  <div className="segmented">
                    {[5, 10, 15, 30].map((sec) => (
                      <button
                        key={sec}
                        type="button"
                        className={`seg-btn ${benchDuration === sec ? 'active' : ''}`}
                        onClick={() => setBenchDuration(sec)}
                      >
                        {sec} s
                      </button>
                    ))}
                  </div>
                  {benchProgress?.running ? (
                    <button className="btn btn-danger" onClick={handleStopBench} type="button">
                      {t.stopBench} ({benchProgress.elapsedSeconds.toFixed(1)}s)
                    </button>
                  ) : (
                    <button className="btn btn-primary" onClick={handleStartBench} type="button">
                      {t.startBench}
                    </button>
                  )}
                </div>
              </div>

              <div className="kpi-grid">
                <div className="panel">
                  <div className="kpi-label">Ø Polling Rate</div>
                  <div className="kpi-val mono" style={{ color: 'var(--accent-primary)' }}>
                    {benchResult ? `${benchResult.averageHz.toFixed(1)} Hz` : '–'}
                  </div>
                  <div className="kpi-sub mono">
                    {benchResult ? `${benchResult.sampleCount} Pakete · Max ${benchResult.maxHz.toFixed(0)} Hz` : 'Noch keine Messung'}
                  </div>
                </div>
                <div className="panel">
                  <div className="kpi-label">Ø Intervall / Jitter</div>
                  <div className="kpi-val mono">
                    {benchResult ? `${benchResult.averageIntervalMs.toFixed(3)} ms` : '–'}
                  </div>
                  <div className="kpi-sub mono">
                    {benchResult ? `StdDev ±${benchResult.jitterStdDevMs.toFixed(3)} ms` : 'QueryPerformanceCounter'}
                  </div>
                </div>
                <div className="panel">
                  <div className="kpi-label">1% / 5% Ausreißer</div>
                  <div className="kpi-val mono" style={{ color: 'var(--status-warn)' }}>
                    {benchResult ? `${benchResult.p99IntervalMs.toFixed(3)} ms` : '–'}
                  </div>
                  <div className="kpi-sub mono">
                    {benchResult ? `5% Ausreißer: ${benchResult.p95IntervalMs.toFixed(3)} ms` : 'Perzentil Analyse'}
                  </div>
                </div>
                <div className="panel">
                  <div className="kpi-label">Stabilitätsindex</div>
                  <div className="kpi-val mono" style={{ color: 'var(--status-ok)' }}>
                    {benchResult ? `${benchResult.stabilityScorePercent.toFixed(1)} %` : '–'}
                  </div>
                  <div className="kpi-sub">Pakete innerhalb ±20% Sollintervall</div>
                </div>
              </div>

              <div className="panel" style={{ marginBottom: 16 }}>
                <div className="panel-head">
                  <span className="panel-title">Paket Intervall Verlauf (ms)</span>
                  <div style={{ display: 'flex', gap: 8 }}>
                    <button className="btn" disabled={!benchResult} onClick={() => handleExportBench('csv')} type="button">CSV Export</button>
                    <button className="btn" disabled={!benchResult} onClick={() => handleExportBench('json')} type="button">JSON Export</button>
                    <button className="btn" onClick={() => invokeHost('openFolder', { kind: 'reports' })} type="button">Berichtsordner</button>
                  </div>
                </div>
                <PollingChart result={benchResult} />
              </div>

              {benchResult && benchResult.histogram.length > 0 && (
                <div className="panel">
                  <div className="panel-head">
                    <span className="panel-title">Intervall Verteilung (Histogramm)</span>
                    <span className="mono" style={{ fontSize: 12 }}>{benchResult.deviceName} · {benchResult.vidPid}</span>
                  </div>
                  <div className="metric-list mono">
                    {benchResult.histogram.map((b) => {
                      const pct = benchResult.sampleCount > 0 ? (b.count / benchResult.sampleCount) * 100 : 0;
                      return (
                        <div key={b.label} className="metric-row" style={{ gap: 14 }}>
                          <span style={{ minWidth: 140 }}>{b.label}</span>
                          <div className="bar-track" style={{ flex: 1, marginTop: 0 }}>
                            <div className="bar-fill" style={{ width: `${pct}%` }} />
                          </div>
                          <strong style={{ minWidth: 96, textAlign: 'right' }}>{b.count} ({pct.toFixed(1)}%)</strong>
                        </div>
                      );
                    })}
                  </div>
                </div>
              )}
            </>
          )}

          {/* VIEW 3: CURVE STUDIO */}
          {view === 'curves' && (
            <>
              <div className="view-head">
                <div>
                  <h1>{t.curvesTitle}</h1>
                  <p>{t.curvesSub}</p>
                </div>
                <div className="segmented">
                  <button className={`seg-btn ${curveSide === 'left' ? 'active' : ''}`} onClick={() => setCurveSide('left')} type="button">
                    {t.leftStick}
                  </button>
                  <button className={`seg-btn ${curveSide === 'right' ? 'active' : ''}`} onClick={() => setCurveSide('right')} type="button">
                    {t.rightStick}
                  </button>
                </div>
              </div>

              <div className="grid-curve">
                <div className="panel">
                  <div className="panel-head">
                    <span className="panel-title">Interaktive Antwortkurve (Punkte direkt ziehen)</span>
                    <label style={{ fontSize: 12, color: 'var(--text-secondary)', display: 'flex', gap: 6, alignItems: 'center' }}>
                      <input type="checkbox" checked={showGhost} onChange={(e) => setShowGhost(e.target.checked)} />
                      Lineare Ghost Kurve
                    </label>
                  </div>
                  <CurveCanvas
                    curve={activeCurve}
                    accentColor={curveSide === 'left' ? '#38BDF8' : '#F43F5E'}
                    liveMagnitude01={curveSide === 'left' ? frame.leftStick.magnitude : frame.rightStick.magnitude}
                    showLinearGhost={showGhost}
                    onChangePoints={(points) => setActiveCurve({ ...activeCurve, name: 'Benutzerdefiniert', points })}
                  />
                </div>

                <div className="panel">
                  <div className="panel-head">
                    <span className="panel-title">Kurven Presets & Share Codes</span>
                    <span className="badge badge-ok mono">{activeCurve.useCubicSpline ? 'Kubisch Monoton' : 'Linear'}</span>
                  </div>

                  <div style={{ display: 'flex', flexWrap: 'wrap', gap: 6, marginBottom: 16 }}>
                    {presets.map((pr) => (
                      <button
                        key={pr.name}
                        type="button"
                        className={`btn ${activeCurve.name === pr.name ? 'btn-primary' : ''}`}
                        onClick={() => setActiveCurve({ ...pr, innerDeadzone: activeCurve.innerDeadzone, outerDeadzone: activeCurve.outerDeadzone })}
                      >
                        {pr.name}
                      </button>
                    ))}
                  </div>

                  <div className="metric-list mono" style={{ marginBottom: 16 }}>
                    {activeCurve.points.slice(1, -1).map((pt, idx) => (
                      <div key={idx} className="metric-row">
                        <span>Stützpunkt {idx + 1}</span>
                        <strong>{pt.x.toFixed(0)} % → {pt.y.toFixed(0)} %</strong>
                      </div>
                    ))}
                  </div>

                  <div className="panel-title" style={{ marginBottom: 6 }}>Offline Share Code (CRC16)</div>
                  <div style={{ display: 'flex', gap: 8, marginBottom: 12 }}>
                    <input className="text-input mono" readOnly value={shareCodeOut} />
                    <button
                      className="btn"
                      type="button"
                      onClick={() => {
                        navigator.clipboard?.writeText(shareCodeOut);
                        notify('Share Code in Zwischenablage kopiert.');
                      }}
                    >
                      Kopieren
                    </button>
                  </div>

                  <div style={{ display: 'flex', gap: 8 }}>
                    <input
                      className="text-input mono"
                      placeholder="SLR1:... einfügen"
                      value={shareCodeIn}
                      onChange={(e) => setShareCodeIn(e.target.value)}
                    />
                    <button className="btn btn-primary" type="button" onClick={handleImportShareCode}>
                      Import
                    </button>
                  </div>
                </div>
              </div>
            </>
          )}

          {/* VIEW 4: DEADZONES & TRIGGERS */}
          {view === 'deadzones' && (
            <>
              <div className="view-head">
                <div>
                  <h1>{t.deadzonesTitle}</h1>
                  <p>{t.deadzonesSub}</p>
                </div>
                <button
                  className="btn btn-primary"
                  type="button"
                  onClick={() => {
                    setLeftCurve({ ...leftCurve, innerDeadzone: circularity.recommendedLeftDeadzone });
                    setRightCurve({ ...rightCurve, innerDeadzone: circularity.recommendedRightDeadzone });
                    notify('Gemessene Drift Empfehlung für beide Sticks übernommen.');
                  }}
                >
                  Auto Empfehlung anwenden ({circularity.recommendedLeftDeadzone}% / {circularity.recommendedRightDeadzone}%)
                </button>
              </div>

              <div className="grid-2">
                <div className="panel">
                  <div className="panel-head">
                    <span className="panel-title">{t.leftStick} & Linker Trigger</span>
                    <span className="badge badge-cyan mono">Drift {circularity.leftRestDriftPercent.toFixed(2)}%</span>
                  </div>
                  <div className="slider-row">
                    <div className="slider-head"><span>Innentotzone</span><strong className="mono">{leftCurve.innerDeadzone.toFixed(1)} %</strong></div>
                    <input className="slider-input" type="range" min={0} max={25} step={0.5} value={leftCurve.innerDeadzone}
                      onChange={(e) => setLeftCurve({ ...leftCurve, innerDeadzone: Number(e.target.value) })} />
                  </div>
                  <div className="slider-row">
                    <div className="slider-head"><span>Außengrenze</span><strong className="mono">{leftCurve.outerDeadzone.toFixed(1)} %</strong></div>
                    <input className="slider-input" type="range" min={75} max={100} step={0.5} value={leftCurve.outerDeadzone}
                      onChange={(e) => setLeftCurve({ ...leftCurve, outerDeadzone: Number(e.target.value) })} />
                  </div>
                  <div className="slider-row">
                    <div className="slider-head"><span>Anti Deadzone</span><strong className="mono">{leftCurve.antiDeadzone.toFixed(1)} %</strong></div>
                    <input className="slider-input" type="range" min={0} max={25} step={0.5} value={leftCurve.antiDeadzone}
                      onChange={(e) => setLeftCurve({ ...leftCurve, antiDeadzone: Number(e.target.value) })} />
                  </div>
                  <div className="slider-row">
                    <div className="slider-head"><span>LT Hair Trigger Schwelle</span><strong className="mono">{ltThreshold.toFixed(0)} %</strong></div>
                    <input className="slider-input" type="range" min={2} max={50} step={1} value={ltThreshold}
                      onChange={(e) => setLtThreshold(Number(e.target.value))} />
                  </div>
                </div>

                <div className="panel">
                  <div className="panel-head">
                    <span className="panel-title">{t.rightStick} & Rechter Trigger</span>
                    <span className="badge badge-red mono">Drift {circularity.rightRestDriftPercent.toFixed(2)}%</span>
                  </div>
                  <div className="slider-row">
                    <div className="slider-head"><span>Innentotzone</span><strong className="mono">{rightCurve.innerDeadzone.toFixed(1)} %</strong></div>
                    <input className="slider-input red" type="range" min={0} max={25} step={0.5} value={rightCurve.innerDeadzone}
                      onChange={(e) => setRightCurve({ ...rightCurve, innerDeadzone: Number(e.target.value) })} />
                  </div>
                  <div className="slider-row">
                    <div className="slider-head"><span>Außengrenze</span><strong className="mono">{rightCurve.outerDeadzone.toFixed(1)} %</strong></div>
                    <input className="slider-input red" type="range" min={75} max={100} step={0.5} value={rightCurve.outerDeadzone}
                      onChange={(e) => setRightCurve({ ...rightCurve, outerDeadzone: Number(e.target.value) })} />
                  </div>
                  <div className="slider-row">
                    <div className="slider-head"><span>Anti Deadzone</span><strong className="mono">{rightCurve.antiDeadzone.toFixed(1)} %</strong></div>
                    <input className="slider-input red" type="range" min={0} max={25} step={0.5} value={rightCurve.antiDeadzone}
                      onChange={(e) => setRightCurve({ ...rightCurve, antiDeadzone: Number(e.target.value) })} />
                  </div>
                  <div className="slider-row">
                    <div className="slider-head"><span>RT Hair Trigger Schwelle</span><strong className="mono">{rtThreshold.toFixed(0)} %</strong></div>
                    <input className="slider-input red" type="range" min={2} max={50} step={1} value={rtThreshold}
                      onChange={(e) => setRtThreshold(Number(e.target.value))} />
                  </div>
                </div>
              </div>
            </>
          )}

          {/* VIEW 5: PROFILES VAULT */}
          {view === 'profiles' && (
            <>
              <div className="view-head">
                <div>
                  <h1>{t.profilesTitle}</h1>
                  <p>{t.profilesSub}</p>
                </div>
                <button className="btn" onClick={() => invokeHost('openFolder', { kind: 'profiles' })} type="button">
                  Profilordner öffnen
                </button>
              </div>

              <div className="panel" style={{ marginBottom: 16, display: 'flex', gap: 10, alignItems: 'center' }}>
                <input
                  className="text-input"
                  value={profileName}
                  onChange={(e) => setProfileName(e.target.value)}
                  placeholder="Profilname eingeben..."
                />
                <button className="btn btn-primary" onClick={handleSaveProfile} type="button">
                  {t.saveProfile}
                </button>
              </div>

              <div className="grid-2">
                <div className="panel">
                  <div className="panel-head">
                    <span className="panel-title">Gespeicherte Profile ({profiles.length})</span>
                  </div>
                  <div className="metric-list">
                    {profiles.map((p) => (
                      <div key={p.id} className="metric-row" style={{ flexDirection: 'column', alignItems: 'stretch', gap: 8 }}>
                        <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center' }}>
                          <strong>{p.name}</strong>
                          <span className="badge badge-cyan mono">{p.targetPollingHz} Hz</span>
                        </div>
                        <div className="mono" style={{ fontSize: 11, color: 'var(--text-secondary)' }}>
                          L: {p.leftCurve.name} ({p.leftCurve.innerDeadzone}%) · R: {p.rightCurve.name} ({p.rightCurve.innerDeadzone}%)
                        </div>
                        <div style={{ display: 'flex', gap: 8 }}>
                          <button className="btn btn-primary" onClick={() => handleLoadProfile(p)} type="button">Laden</button>
                          <button className="btn btn-danger" onClick={() => handleDeleteProfile(p.id)} type="button">Löschen</button>
                        </div>
                      </div>
                    ))}
                  </div>
                </div>

                <div className="panel">
                  <div className="panel-head">
                    <span className="panel-title">Profil Diff Vergleich</span>
                    <button className="btn" onClick={handleDiffProfiles} type="button">Vergleichen</button>
                  </div>
                  <div style={{ display: 'grid', gridTemplateColumns: '1fr 1fr', gap: 8, marginBottom: 12 }}>
                    <select className="select-input" value={diffA} onChange={(e) => setDiffA(e.target.value)}>
                      <option value="">Profil A wählen</option>
                      {profiles.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
                    </select>
                    <select className="select-input" value={diffB} onChange={(e) => setDiffB(e.target.value)}>
                      <option value="">Profil B wählen</option>
                      {profiles.map((p) => <option key={p.id} value={p.id}>{p.name}</option>)}
                    </select>
                  </div>
                  <div className="metric-list mono">
                    {diffItems.length === 0 ? (
                      <div className="metric-row"><span>Keine Unterschiede angezeigt</span><strong>Zwei Profile wählen</strong></div>
                    ) : (
                      diffItems.map((d) => (
                        <div key={d.field} className="metric-row">
                          <span>{d.field}</span>
                          <strong>{d.valueA} → {d.valueB}</strong>
                        </div>
                      ))
                    )}
                  </div>
                </div>
              </div>
            </>
          )}

          {/* VIEW 6: OBS OVERLAY */}
          {view === 'overlay' && (
            <>
              <div className="view-head">
                <div>
                  <h1>{t.overlayTitle}</h1>
                  <p>{t.overlaySub}</p>
                </div>
                <button
                  className={`btn ${overlayState.isRunning ? 'btn-danger' : 'btn-primary'}`}
                  type="button"
                  onClick={() => handleToggleOverlay(!overlayState.isRunning)}
                >
                  {overlayState.isRunning ? 'Overlay Server stoppen' : 'Overlay Server starten (127.0.0.1)'}
                </button>
              </div>

              <div className="grid-curve">
                <div className="panel">
                  <div className="panel-head">
                    <span className="panel-title">Live Vorschau (Transparente Browser Source)</span>
                    <span className={`badge ${overlayState.isRunning ? 'badge-ok' : 'badge-warn'} mono`}>
                      {overlayState.isRunning ? 'AKTIV' : 'GESTOPPT'}
                    </span>
                  </div>
                  <div className="checkerboard">
                    <svg viewBox="0 0 400 220" style={{ width: 340, height: 'auto' }}>
                      <path
                        d="M92,42 C125,30 275,30 308,42 C345,56 365,126 348,172 C335,204 295,198 273,162 C255,136 145,136 127,162 C105,198 65,204 52,172 C35,126 55,56 92,42 Z"
                        fill="rgba(12,14,18,0.9)"
                        stroke="#38BDF8"
                        strokeWidth="2"
                      />
                      <circle cx="122" cy="96" r="24" fill="rgba(56,189,248,0.12)" stroke="#38BDF8" strokeWidth="1.8" />
                      <circle cx={122 + frame.leftStick.x * 16} cy={96 - frame.leftStick.y * 16} r="8" fill="#38BDF8" />
                      <circle cx="238" cy="122" r="24" fill="rgba(244,63,94,0.12)" stroke="#F43F5E" strokeWidth="1.8" />
                      <circle cx={238 + frame.rightStick.x * 16} cy={122 - frame.rightStick.y * 16} r="8" fill="#F43F5E" />
                      <rect x="158" y="162" width="84" height="24" rx="6" fill="rgba(18,21,27,0.95)" stroke="rgba(255,255,255,0.16)" />
                      <text x="200" y="178" textAnchor="middle" fill="#38BDF8" fontSize="11.5" fontFamily="JetBrains Mono, Consolas, monospace">
                        {Math.round(frame.livePollingHz)} Hz
                      </text>
                    </svg>
                  </div>
                </div>

                <div className="panel">
                  <div className="panel-head">
                    <span className="panel-title">OBS Studio Einrichtung</span>
                  </div>
                  <div style={{ display: 'flex', gap: 8, marginBottom: 14 }}>
                    <input className="text-input mono" readOnly value={overlayState.url} />
                    <button
                      className="btn"
                      type="button"
                      onClick={() => {
                        navigator.clipboard?.writeText(overlayState.url);
                        notify('OBS URL kopiert.');
                      }}
                    >
                      Kopieren
                    </button>
                  </div>
                  <div className="metric-list mono">
                    <div className="metric-row"><span>Empfohlene Breite</span><strong>420 px</strong></div>
                    <div className="metric-row"><span>Empfohlene Höhe</span><strong>240 px</strong></div>
                    <div className="metric-row"><span>Netzwerk Bindung</span><strong>Nur 127.0.0.1 (Lokal)</strong></div>
                    <div className="metric-row"><span>WebSocket Takt</span><strong>60 FPS Live</strong></div>
                  </div>
                </div>
              </div>
            </>
          )}

          {/* VIEW 7: HARDWARE AUDIT */}
          {view === 'audit' && (
            <>
              <div className="view-head">
                <div>
                  <h1>{t.auditTitle}</h1>
                  <p>{t.auditSub}</p>
                </div>
                <div style={{ display: 'flex', gap: 8 }}>
                  <button className="btn" onClick={() => invokeHost('openFolder', { kind: 'logs' })} type="button">Logordner öffnen</button>
                  <button className="btn btn-primary" onClick={handleRunAudit} type="button">Read Only Audit ausführen</button>
                </div>
              </div>

              <div className="grid-2">
                <div className="panel">
                  <div className="panel-head">
                    <span className="panel-title">Erkannte Controller ({devices.length})</span>
                  </div>
                  <div className="metric-list mono">
                    {devices.length === 0 ? (
                      <div className="metric-row"><span>Status</span><strong>Kein USB Gamecontroller gefunden</strong></div>
                    ) : (
                      devices.map((d) => (
                        <div key={d.id} className="metric-row" style={{ flexDirection: 'column', alignItems: 'stretch', gap: 6 }}>
                          <div style={{ display: 'flex', justifyContent: 'space-between' }}>
                            <strong>{d.name}</strong>
                            <span>{d.vidHex} / {d.pidHex}</span>
                          </div>
                          <span style={{ fontSize: 11, color: 'var(--text-secondary)' }}>{d.capabilities.statusSummary}</span>
                        </div>
                      ))
                    )}
                  </div>
                </div>

                <div className="panel">
                  <div className="panel-head">
                    <span className="panel-title">Audit Ergebnis (Fail Closed)</span>
                    <span className="badge badge-ok mono">Read Only Sicher</span>
                  </div>
                  {auditReport ? (
                    <div className="metric-list mono">
                      <div className="metric-row"><span>Adapter</span><strong>{auditReport.adapterId}</strong></div>
                      <div className="metric-row"><span>Gerät</span><strong>{auditReport.deviceName}</strong></div>
                      <div className="metric-row"><span>VID / PID</span><strong>{auditReport.vidPid}</strong></div>
                      <div className="metric-row"><span>Vendor HID Kanal</span><strong>{auditReport.vendorChannelDetected ? 'Erkannt' : 'Nicht vorhanden'}</strong></div>
                      <div className="metric-row"><span>Report Längen (In/Out/Feat)</span><strong>{auditReport.inputReportBytes}B / {auditReport.outputReportBytes}B / {auditReport.featureReportBytes}B</strong></div>
                      <div className="metric-row"><span>Onboard Schreibzugriff</span><strong>{auditReport.onboardWriteEnabled ? 'Freigegeben' : 'Gesperrt (Phase 4)'}</strong></div>
                      <div style={{ fontSize: 12, color: 'var(--text-secondary)', marginTop: 6, fontFamily: 'var(--font-ui)' }}>
                        {auditReport.safetyNotice}
                      </div>
                    </div>
                  ) : (
                    <p style={{ fontSize: 13, color: 'var(--text-secondary)' }}>
                      Klicke auf <strong>Read Only Audit ausführen</strong>, um die HID Report Deskriptoren und Vendor Kanäle des aktiven Controllers ohne Schreibzugriff zu prüfen.
                    </p>
                  )}
                </div>
              </div>
            </>
          )}
        </main>
      </div>

      {toast && <div className="toast">{toast}</div>}
    </div>
  );
}
