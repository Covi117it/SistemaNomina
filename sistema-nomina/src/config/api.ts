import axios from "axios";

export const API_URL = import.meta.env.VITE_API_URL || (import.meta.env.DEV ? 'http://localhost:5289' : 'https://sistemanomina.onrender.com');

export const ENDPOINTS = {
  HEALTH: `${API_URL}/api/health`,
  EMPLEADOS: `${API_URL}/api/empleados`,
  NOMINA: `${API_URL}/api/nomina`,
  CONFIG: `${API_URL}/api/config`,
  AUTH: `${API_URL}/api/auth`,
  USUARIOS: `${API_URL}/api/usuarios`,
};

// Token activo mantenido exclusivamente en memoria RAM (nunca en localStorage)
let inMemoryAuthToken: string | null = null;

export const setAuthToken = (token: string | null): void => {
  inMemoryAuthToken = token;
};

export const getAuthToken = (): string | null => inMemoryAuthToken;

export const clearAuthToken = (): void => {
  inMemoryAuthToken = null;
};

axios.interceptors.request.use((config) => {
  if (inMemoryAuthToken) {
    config.headers.Authorization = `Bearer ${inMemoryAuthToken}`;
  }
  return config;
}, (error) => {
  return Promise.reject(error);
});

axios.interceptors.response.use(
  (response) => response,
  (error) => {
    if (error.response?.status === 401 && inMemoryAuthToken) {
      console.warn('[Axios] Sesión expirada o no autorizada (401). Limpiando credenciales...');
      clearAuthToken();
      localStorage.removeItem('auth_user');
      window.dispatchEvent(new Event('auth:unauthorized'));
    }
    return Promise.reject(error);
  }
);
