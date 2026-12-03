interface PendingCall {
  resolve: (value: unknown) => void;
  reject: (err: Error) => void;
}

type EventListener = (payload: unknown) => void;

class WebViewBridgeClient {
  private pending = new Map<string, PendingCall>();
  private listeners = new Map<string, Set<EventListener>>();
  private initialized = false;

  public isHostAvailable(): boolean {
    return typeof window !== 'undefined' && Boolean((window as unknown as { chrome?: { webview?: unknown } }).chrome?.webview);
  }

  public init(): void {
    if (this.initialized || !this.isHostAvailable()) return;
    this.initialized = true;

    const webview = (window as unknown as {
      chrome: { webview: { addEventListener: (name: string, cb: (ev: { data: unknown }) => void) => void } }
    }).chrome.webview;

    webview.addEventListener('message', (ev) => {
      const msg = typeof ev.data === 'string' ? JSON.parse(ev.data) : ev.data;
      if (!msg || typeof msg !== 'object') return;

      if (msg.type === 'response' && msg.id) {
        const entry = this.pending.get(msg.id);
        if (!entry) return;
        this.pending.delete(msg.id);
        if (msg.ok) entry.resolve(msg.data);
        else entry.reject(new Error(msg.error || 'Неизвестная ошибка моста WebView2'));
      } else if (msg.type === 'event' && msg.eventName) {
        const set = this.listeners.get(msg.eventName);
        if (set) {
          set.forEach((cb) => cb(msg.payload));
        }
      }
    });
  }

  public on<T = unknown>(eventName: string, handler: (payload: T) => void): () => void {
    this.init();
    if (!this.listeners.has(eventName)) {
      this.listeners.set(eventName, new Set());
    }
    const wrapped = handler as EventListener;
    this.listeners.get(eventName)!.add(wrapped);
    return () => this.listeners.get(eventName)?.delete(wrapped);
  }

  public call<T = unknown>(action: string, payload?: Record<string, unknown>): Promise<T> {
    this.init();
    if (!this.isHostAvailable()) {
      return Promise.reject(new Error('Запустите osu!helper.exe — требуется хост WebView2.'));
    }

    const id = crypto.randomUUID ? crypto.randomUUID() : `${Date.now()}-${Math.random()}`;
    return new Promise<T>((resolve, reject) => {
      this.pending.set(id, {
        resolve: resolve as (v: unknown) => void,
        reject
      });

      const webview = (window as unknown as {
        chrome: { webview: { postMessage: (data: unknown) => void } }
      }).chrome.webview;

      webview.postMessage({ id, action, payload: payload ?? null });

      setTimeout(() => {
        if (this.pending.has(id)) {
          this.pending.delete(id);
          reject(new Error(`Таймаут запроса ${action}`));
        }
      }, 30000);
    });
  }
}

export const bridge = new WebViewBridgeClient();
