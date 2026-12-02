type PendingRequest = {
  resolve: (data: unknown) => void;
  reject: (err: Error) => void;
};

type EventHandler = (data: unknown) => void;

declare global {
  interface Window {
    chrome?: {
      webview?: {
        postMessage: (msg: unknown) => void;
        addEventListener: (type: 'message', listener: (ev: { data: unknown }) => void) => void;
      };
    };
  }
}

const pending = new Map<string, PendingRequest>();
const listeners = new Map<string, Set<EventHandler>>();
let seq = 0;
let initialized = false;

function ensureInitialized() {
  if (initialized) return;
  initialized = true;
  const wv = window.chrome?.webview;
  if (!wv) return;

  wv.addEventListener('message', (ev) => {
    try {
      const msg = typeof ev.data === 'string' ? JSON.parse(ev.data) : ev.data;
      if (!msg || typeof msg !== 'object') return;

      if ('event' in msg && typeof msg.event === 'string') {
        const set = listeners.get(msg.event);
        if (set) {
          set.forEach((fn) => fn(msg.data));
        }
        return;
      }

      if ('id' in msg && typeof msg.id === 'string') {
        const req = pending.get(msg.id);
        if (req) {
          pending.delete(msg.id);
          if (msg.ok) req.resolve(msg.data);
          else req.reject(new Error(msg.error || 'Host Fehler'));
        }
      }
    } catch {
      // Ignore malformed IPC frame
    }
  });
}

export function isWebViewHost(): boolean {
  return Boolean(window.chrome?.webview);
}

export function invokeHost<T>(command: string, payload?: unknown): Promise<T> {
  ensureInitialized();
  const wv = window.chrome?.webview;
  if (!wv) {
    return Promise.reject(new Error('WebView2 Host nicht verbunden (Browser Vorschau).'));
  }

  const id = `req_${++seq}_${Date.now()}`;
  return new Promise<T>((resolve, reject) => {
    pending.set(id, {
      resolve: (d) => resolve(d as T),
      reject,
    });
    wv.postMessage({ id, command, payload: payload ?? null });
    window.setTimeout(() => {
      if (pending.has(id)) {
        pending.delete(id);
        reject(new Error(`Timeout bei Befehl: ${command}`));
      }
    }, 8000);
  });
}

export function subscribeHostEvent<T>(eventName: string, handler: (data: T) => void): () => void {
  ensureInitialized();
  let set = listeners.get(eventName);
  if (!set) {
    set = new Set<EventHandler>();
    listeners.set(eventName, set);
  }
  const wrapped: EventHandler = (d) => handler(d as T);
  set.add(wrapped);
  return () => {
    set?.delete(wrapped);
  };
}
