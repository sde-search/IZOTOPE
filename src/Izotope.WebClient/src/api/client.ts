import type { ApiErrorBody, DevKeyResponse, PlayerMe } from './types';
import { ApiError } from './types';

export const API_KEY_STORAGE = 'izo_api_key';
let activeKey = '';

export function getStoredKey(): string {
  try {
    return localStorage.getItem(API_KEY_STORAGE) ?? '';
  } catch {
    return '';
  }
}

export function getApiKey(): string {
  return activeKey || getStoredKey();
}

export function setApiKey(key: string): void {
  activeKey = key.trim();
  try {
    if (activeKey) localStorage.setItem(API_KEY_STORAGE, activeKey);
    else localStorage.removeItem(API_KEY_STORAGE);
  } catch {
    // storage may be unavailable in private mode; module state still works
  }
}

export interface RequestOptions {
  method?: 'GET' | 'POST' | 'PUT' | 'PATCH' | 'DELETE';
  body?: unknown;
  auth?: boolean;
  idempotencyKey?: string;
  signal?: AbortSignal;
}

async function parseBody(response: Response): Promise<unknown> {
  const text = await response.text();
  if (!text) return undefined;
  try {
    return JSON.parse(text);
  } catch {
    return text;
  }
}

export async function request<T>(path: string, options: RequestOptions = {}): Promise<T> {
  const method = options.method ?? 'GET';
  const headers: Record<string, string> = { Accept: 'application/json' };
  if (options.body !== undefined) headers['Content-Type'] = 'application/json';
  if (options.auth !== false) {
    const key = getApiKey();
    if (key) headers.Authorization = `Bearer ${key}`;
  }
  if (options.idempotencyKey) headers['Idempotency-Key'] = options.idempotencyKey;

  let response: Response;
  try {
    response = await fetch(path, {
      method,
      headers,
      body: options.body === undefined ? undefined : JSON.stringify(options.body),
      signal: options.signal,
    });
  } catch (error) {
    if ((error as Error)?.name === 'AbortError') throw error;
    throw new ApiError(0, { error: 'Сервер недоступен (сетевая ошибка).' }, 'network');
  }

  const payload = await parseBody(response);
  if (!response.ok) {
    const body: ApiErrorBody = typeof payload === 'object' && payload !== null
      ? (payload as ApiErrorBody)
      : { error: typeof payload === 'string' && payload ? payload : `HTTP ${response.status}` };
    throw new ApiError(response.status, body);
  }
  return payload as T;
}

export class AuthError extends Error {
  constructor(message: string) {
    super(message);
    this.name = 'AuthError';
  }
}

/** Resolve session: stored key first, otherwise dev-key autologin. */
export async function resolveSession(): Promise<PlayerMe> {
  const stored = getStoredKey();
  if (stored) {
    activeKey = stored;
    try {
      return await request<PlayerMe>('/api/auth/me');
    } catch (error) {
      if (!(error instanceof ApiError) || (error.status !== 401 && error.status !== 403)) {
        throw error;
      }
      setApiKey('');
    }
  }

  let dev: DevKeyResponse;
  try {
    dev = await request<DevKeyResponse>('/api/auth/dev-key', { auth: false });
  } catch (error) {
    if (error instanceof ApiError && error.status === 404) {
      throw new AuthError('Автовход недоступен. Введите API-ключ игрока.');
    }
    throw error;
  }
  if (!dev?.apiKey) throw new AuthError('Сервер не вернул dev-ключ.');
  setApiKey(dev.apiKey);
  return request<PlayerMe>('/api/auth/me');
}

/** Manual login by key, verifies via /api/auth/me. */
export async function loginWithKey(key: string): Promise<PlayerMe> {
  const trimmed = key.trim();
  if (!trimmed) throw new AuthError('Ключ пуст.');
  const previous = getApiKey();
  setApiKey(trimmed);
  try {
    return await request<PlayerMe>('/api/auth/me');
  } catch (error) {
    setApiKey(previous);
    if (error instanceof ApiError && error.status === 401) {
      throw new AuthError('Ключ не принят сервером (401).');
    }
    throw error;
  }
}
