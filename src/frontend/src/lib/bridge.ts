interface PendingCall {
  resolve: (value: unknown) => void;
  reject: (err: Error) => void;
}

type EventListener = (payload: unknown) => void;

interface WebView2Host {
  addEventListener: (name: string, cb: (ev: { data: unknown }) => void) => void;
  postMessage: (data: unknown) => void;
}

interface PhotinoExternalHost {
  sendMessage: (message: string) => void;
  receiveMessage: (cb: (message: string) => void) => void;
}

type BridgeTransport = 'webview2' | 'photino' | 'none';

class WebViewBridgeClient {
  private pending = new Map<string, PendingCall>();
  private listeners = new Map<string, Set<EventListener>>();
  private initialized = false;

  private getTransport(): BridgeTransport {
    if (typeof window === 'undefined') return 'none';
    const win = window as unknown as {
      chrome?: { webview?: WebView2Host };
      external?: PhotinoExternalHost;
    };
    if (win.chrome?.webview) return 'webview2';
    if (win.external && typeof win.external.sendMessage === 'function') return 'photino';
    return 'none';
  }

  public isHostAvailable(): boolean {
    return this.getTransport() !== 'none';
  }

  private handleIncomingRaw(raw: unknown): void {
    const msg = typeof raw === 'string' ? JSON.parse(raw) : raw;
    if (!msg || typeof msg !== 'object') return;

    const typed = msg as { type?: string; id?: string; ok?: boolean; data?: unknown; error?: string; eventName?: string; payload?: unknown };

    if (typed.type === 'response' && typed.id) {
      const entry = this.pending.get(typed.id);
      if (!entry) return;
      this.pending.delete(typed.id);
      if (typed.ok) entry.resolve(typed.data);
      else entry.reject(new Error(typed.error || 'Unknown host bridge error'));
    } else if (typed.type === 'event' && typed.eventName) {
      const set = this.listeners.get(typed.eventName);
      if (set) {
        set.forEach((cb) => cb(typed.payload));
      }
    }
  }

  public init(): void {
    const transport = this.getTransport();
    if (this.initialized || transport === 'none') return;
    this.initialized = true;

    const win = window as unknown as {
      chrome?: { webview?: WebView2Host };
      external?: PhotinoExternalHost;
    };

    if (transport === 'webview2' && win.chrome?.webview) {
      win.chrome.webview.addEventListener('message', (ev) => this.handleIncomingRaw(ev.data));
    } else if (transport === 'photino' && win.external?.receiveMessage) {
      win.external.receiveMessage((raw) => this.handleIncomingRaw(raw));
    }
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
    const transport = this.getTransport();
    if (transport === 'none') {
      return Promise.reject(new Error('Native WebView host not detected. Launch via osu!helper.'));
    }

    const id = crypto.randomUUID ? crypto.randomUUID() : `${Date.now()}-${Math.random()}`;
    return new Promise<T>((resolve, reject) => {
      this.pending.set(id, {
        resolve: resolve as (v: unknown) => void,
        reject
      });

      const win = window as unknown as {
        chrome?: { webview?: WebView2Host };
        external?: PhotinoExternalHost;
      };
      const req = { id, action, payload: payload ?? null };

      if (transport === 'webview2' && win.chrome?.webview) {
        win.chrome.webview.postMessage(req);
      } else if (transport === 'photino' && win.external) {
        win.external.sendMessage(JSON.stringify(req));
      }

      setTimeout(() => {
        if (this.pending.has(id)) {
          this.pending.delete(id);
          reject(new Error(`Bridge timeout for action: ${action}`));
        }
      }, 30000);
    });
  }
}

export const bridge = new WebViewBridgeClient();
