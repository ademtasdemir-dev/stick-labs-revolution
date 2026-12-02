export interface StickVector {
  x: number;
  y: number;
  magnitude: number;
  angleDeg: number;
  rawX: number;
  rawY: number;
}

export interface ControllerCapabilities {
  hasUniversalTelemetry: boolean;
  hasVendorHidChannel: boolean;
  supportsOnboardRead: boolean;
  supportsOnboardWrite: boolean;
  supportsPollingRateConfig: boolean;
  maxPollingRateHz: number;
  adapterName: string;
  vendorChannelPath: string | null;
  statusSummary: string;
}

export interface ControllerDeviceInfo {
  id: string;
  name: string;
  vendorId: number;
  productId: number;
  vidHex: string;
  pidHex: string;
  transport: string;
  xInputSlot: number | null;
  isConnected: boolean;
  capabilities: ControllerCapabilities;
}

export interface ControllerStateFrame {
  timestampTicks: number;
  deviceId: string;
  inputSource: string;
  leftStick: StickVector;
  rightStick: StickVector;
  leftTrigger: number;
  rightTrigger: number;
  buttonsMask: number;
  activeButtons: string[];
  livePollingHz: number;
  liveIntervalMs: number;
  liveP99IntervalMs: number;
}

export interface CircularityAuditSnapshot {
  leftErrorPercent: number;
  rightErrorPercent: number;
  leftSectorsCovered: number;
  rightSectorsCovered: number;
  leftRestDriftPercent: number;
  rightRestDriftPercent: number;
  recommendedLeftDeadzone: number;
  recommendedRightDeadzone: number;
  leftSectorMaxRadius: number[];
  rightSectorMaxRadius: number[];
}

export interface CurvePoint {
  x: number;
  y: number;
}

export interface StickCurveConfig {
  name: string;
  points: CurvePoint[];
  innerDeadzone: number;
  outerDeadzone: number;
  antiDeadzone: number;
  useCubicSpline: boolean;
}

export interface HistogramBucket {
  label: string;
  minMs: number;
  maxMs: number;
  count: number;
}

export interface PollingBenchmarkResult {
  completedUtc: string;
  deviceName: string;
  vidPid: string;
  sampleCount: number;
  durationSeconds: number;
  averageHz: number;
  minHz: number;
  maxHz: number;
  averageIntervalMs: number;
  minIntervalMs: number;
  maxIntervalMs: number;
  p95IntervalMs: number;
  p99IntervalMs: number;
  jitterStdDevMs: number;
  stabilityScorePercent: number;
  timelineSamplesMs: number[];
  histogram: HistogramBucket[];
}

export interface BenchmarkProgress {
  running: boolean;
  samples: number;
  elapsedSeconds: number;
  targetSeconds: number;
}

export interface ControllerProfile {
  schemaVersion: number;
  id: string;
  name: string;
  deviceHint: string;
  tags: string[];
  createdUtc: string;
  updatedUtc: string;
  leftCurve: StickCurveConfig;
  rightCurve: StickCurveConfig;
  leftTriggerThreshold: number;
  rightTriggerThreshold: number;
  targetPollingHz: number;
  notes: string;
  isAutoBackup: boolean;
}

export interface ProfileDiffItem {
  field: string;
  valueA: string;
  valueB: string;
}

export interface HardwareAuditReport {
  adapterId: string;
  deviceName: string;
  vidPid: string;
  vendorChannelDetected: boolean;
  vendorChannelPath: string | null;
  inputReportBytes: number;
  outputReportBytes: number;
  featureReportBytes: number;
  onboardWriteEnabled: boolean;
  safetyNotice: string;
}

export interface AimSessionRecord {
  id: string;
  completedUtc: string;
  drillMode: 'SmoothTrack' | 'ReactiveStrafe' | 'MicroFlick';
  durationSeconds: number;
  curveName: string;
  curveShareCode: string;
  sensitivity: number;
  timeOnTargetPercent: number;
  averageErrorPx: number;
  longestHoldSeconds: number;
  slipsPerMinute: number;
  overshootCount: number;
  sampleCount: number;
}

export interface AimCurveSummary {
  curveName: string;
  sessionCount: number;
  avgTimeOnTargetPercent: number;
  avgErrorPx: number;
  avgLongestHoldSeconds: number;
  avgSlipsPerMinute: number;
}

export interface AimAbComparison {
  curveA: AimCurveSummary;
  curveB: AimCurveSummary;
  deltaTimeOnTargetPercent: number;
  deltaErrorPx: number;
  deltaSlipsPerMinute: number;
  winnerSummary: string;
}

export interface GameProfileRule {
  id: string;
  gameTitle: string;
  processName: string;
  profileId: string;
  enabled: boolean;
  totalPlaytimeMinutes: number;
  lastDetectedUtc: string | null;
}

export interface GameWatcherStatus {
  isEnabled: boolean;
  activeGameRuleId: string | null;
  activeGameTitle: string | null;
  activeProfileId: string | null;
  rules: GameProfileRule[];
}

export interface OnboardSlotConfig {
  slot: number;
  pollingRateHz: number;
  leftCurve: StickCurveConfig;
  rightCurve: StickCurveConfig;
  leftTriggerThreshold: number;
  rightTriggerThreshold: number;
  leftStickTrajectory: 'Circle' | 'Raw';
  rightStickTrajectory: 'Circle' | 'Raw';
  rawSnapshotHex: string;
  readUtc: string;
}

export interface OnboardWriteResult {
  success: boolean;
  slot: number;
  verifiedAfterWrite: boolean;
  rolledBack: boolean;
  backupFilePath: string | null;
  message: string;
  verifiedConfig: OnboardSlotConfig | null;
}

export interface HardwareBackupFile {
  name: string;
  path: string;
  createdUtc: string;
  sizeBytes: number;
}

export interface BootstrapData {
  appVersion: string;
  devices: ControllerDeviceInfo[];
  selectedDeviceId: string | null;
  presets: StickCurveConfig[];
  profiles: ControllerProfile[];
  circularity: CircularityAuditSnapshot;
  lastBenchmark: PollingBenchmarkResult | null;
  aimSessions: AimSessionRecord[];
  gameWatcher: GameWatcherStatus;
  hardwareBackups: HardwareBackupFile[];
  overlay: { isRunning: boolean; url: string };
  paths: { profiles: string; reports: string; logs: string; hardwareBackups?: string };
}

export interface TelemetryTickPayload {
  frame: ControllerStateFrame;
  circularity: CircularityAuditSnapshot;
  benchmarkProgress: BenchmarkProgress | null;
}
