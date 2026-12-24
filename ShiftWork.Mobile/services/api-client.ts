import axios, { AxiosInstance, AxiosRequestConfig, InternalAxiosRequestConfig } from 'axios';
import { router } from 'expo-router';
import { API_BASE_URL } from './api-base';
import { CLIENT_HEADERS } from './client-info';
import { deletionSent } from './deletion-sent';
import { currentToken, getAccessToken, isAccountSession, renew } from './session';
import { askSecondStep } from './second-step-gate';
import { logger } from '@/utils/logger';
import { useAuthStore } from '@/store/authStore';

const API_TIMEOUT = 30000;
/** Asked before there is a session. A 401 here is about what the person typed. */
const WITHOUT_SESSION = new Set(['/api/auth/sign-in', '/api/auth/sign-in/code', '/api/auth/password/forgot', '/api/auth/email/resend', '/api/auth/sign-up']);
type Request = InternalAxiosRequestConfig & { repeated?: boolean };

class ApiClient {
  private client: AxiosInstance;
  private inflight: Map<string, Promise<any>> = new Map();
  private ending: Promise<void> | null = null;

  constructor() {
    this.client = axios.create({
      baseURL: API_BASE_URL,
      timeout: API_TIMEOUT,
      headers: {
        'Content-Type': 'application/json',
        ...CLIENT_HEADERS,
      },
    });

    // Helpful during dev to verify the resolved API base
    logger.log('[API] Base URL:', this.client.defaults.baseURL);

    // Request interceptor to add auth token
    this.client.interceptors.request.use(
      async (config) => {
        const token = WITHOUT_SESSION.has(config.url ?? '') ? null : await getAccessToken();
        if (token) {
          config.headers.Authorization = `Bearer ${token}`;
        } else if (__DEV__ && process.env.EXPO_PUBLIC_DEV_TOKEN) {
          // DEV-ONLY fallback — strip EXPO_PUBLIC_DEV_TOKEN before any production build.
          config.headers.Authorization = `Bearer ${process.env.EXPO_PUBLIC_DEV_TOKEN}`;
        }

        // Workaround Android RN cache rename bug: avoid shared cache entries
        // Add no-cache headers and a small cache-busting param for GETs
        if (config.method?.toLowerCase() === 'get') {
          config.headers['Cache-Control'] = 'no-cache';
          config.headers['Pragma'] = 'no-cache';
          const ts = Date.now();
          const existingParams = (config.params ?? {}) as Record<string, any>;
          const { noCacheBust, ...rest } = existingParams;
          // Only add cache buster if caller didn't explicitly opt-out
          if (!noCacheBust) {
            config.params = { ...rest, _ts: ts };
          } else {
            config.params = rest; // strip the flag from the outgoing request
          }
        }
        
        return config;
      },
      (error) => {
        return Promise.reject(error);
      }
    );

    // Response interceptor for error handling
    this.client.interceptors.response.use(
      (response) => response,
      async (error) => {
        if (error.response) {
          if (error.response.status === 401 && !WITHOUT_SESSION.has(error.config?.url ?? '')) {
            const next = await this.afterUnauthorized(error.config);
            if (next === 'repeat') {
              (error.config as Request).repeated = true;
              return this.client.request(error.config);
            }
            if (next === 'offline') {
              return Promise.reject({ message: 'Network error. Please check your connection and API URL.', statusCode: 0 });
            }
          }

          if (error.response.status === 403 && error.response.data?.code === 'second_step_required') askSecondStep();

          // Server responded with error status
          logger.error('[API] Error Response:', {
            status: error.response.status,
            statusText: error.response.statusText,
            data: error.response.data,
            url: error.config?.url,
            method: error.config?.method
          });
          const isUnauthorized = error.response.status === 401;
          return Promise.reject({
            message: isUnauthorized
              ? 'Your session expired. Please sign in again.'
              : error.response.data?.message || 'An error occurred',
            statusCode: error.response.status,
            code: error.response.data?.code,
            data: error.response.data,
            errors: error.response.data?.errors,
            problems: error.response.headers?.['x-problem-codes'],
          });
        } else if (error.request) {
          // Request made but no response
          logger.error('[API] Network Error - No Response:', {
            url: error.config?.url,
            method: error.config?.method,
            baseURL: error.config?.baseURL,
            message: error.message
          });
          return Promise.reject({
            message: 'Network error. Please check your connection and API URL.',
            statusCode: 0,
          });
        } else {
          // Something else happened
          logger.error('[API] Request Setup Error:', error.message);
          return Promise.reject({
            message: error.message,
            statusCode: -1,
          });
        }
      }
    );
  }

  async get<T>(url: string, config?: AxiosRequestConfig): Promise<T> {
    const paramsKey = JSON.stringify(config?.params ?? {});
    const key = `GET ${url}?${paramsKey}`;
    const existing = this.inflight.get(key);
    if (existing) {
      return existing as Promise<T>;
    }
    const p = this.client
      .get<T>(url, config)
      .then((response) => {
        this.inflight.delete(key);
        return response.data;
      })
      .catch((err) => {
        this.inflight.delete(key);
        throw err;
      });
    this.inflight.set(key, p);
    return p as Promise<T>;
  }

  async post<T>(url: string, data?: any, config?: AxiosRequestConfig): Promise<T> {
    const response = await this.client.post<T>(url, data, config);
    return response.data;
  }

  async put<T>(url: string, data?: any, config?: AxiosRequestConfig): Promise<T> {
    const response = await this.client.put<T>(url, data, config);
    return response.data;
  }

  async patch<T>(url: string, data?: any, config?: AxiosRequestConfig): Promise<T> {
    const response = await this.client.patch<T>(url, data, config);
    return response.data;
  }

  async delete<T>(url: string, config?: AxiosRequestConfig): Promise<T> {
    const response = await this.client.delete<T>(url, config);
    return response.data;
  }

  // Update base URL if needed
  setBaseURL(url: string) {
    this.client.defaults.baseURL = url;
  }

  // Get the current base URL
  async getBaseURL(): Promise<string> {
    return this.client.defaults.baseURL || API_BASE_URL;
  }

  /** Renews and repeats once. Right after a renewal a 401 is about that route, so it doesn't sign anybody out. */
  private async afterUnauthorized(config: Request): Promise<'repeat' | 'offline' | 'refused'> {
    if (config.repeated) return 'refused';
    if (await isAccountSession()) {
      const sent = String(config.headers?.Authorization ?? '');
      // Another request already renewed while this one was on its way.
      if (sent !== `Bearer ${await currentToken()}`) return 'repeat';
      const result = await renew();
      if (result === 'renewed') return 'repeat';
      if (result === 'offline') return 'offline';
    } else if (!(await currentToken())) {
      return 'refused';
    }
    await this.sessionEnded();
    return 'refused';
  }

  private sessionEnded(): Promise<void> {
    this.ending ??= (async () => {
      const deleted = await deletionSent();
      // Loaded here: the wipe reaches services that are built on this client.
      if (deleted) await (require('./wipe') as typeof import('./wipe')).wipeDevice(deleted, { keepPending: true });
      else await useAuthStore.getState().forget();
      router.replace('/(auth)/login' as any);
    })().finally(() => { this.ending = null; });
    return this.ending;
  }
}

export const apiClient = new ApiClient();
