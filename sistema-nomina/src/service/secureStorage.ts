import { invoke } from '@tauri-apps/api/core';

const DEV_SESSION_KEY = 'auth_session_token_dev';

export const secureStorage = {
  async guardarToken(token: string): Promise<void> {
    try {
      await invoke('guardar_token_seguro', { token });
    } catch (err) {
      console.warn('[secureStorage] Fallo al guardar en Keyring del SO:', err);
      if (import.meta.env.DEV) {
        sessionStorage.setItem(DEV_SESSION_KEY, token);
      }
    }
  },

  async obtenerToken(): Promise<string | null> {
    try {
      const token = await invoke<string | null>('obtener_token_seguro');
      if (token) return token;
    } catch (err) {
      console.warn('[secureStorage] Fallo al leer de Keyring del SO:', err);
    }
    if (import.meta.env.DEV) {
      return sessionStorage.getItem(DEV_SESSION_KEY);
    }
    return null;
  },

  async eliminarToken(): Promise<void> {
    try {
      await invoke('eliminar_token_seguro');
    } catch (err) {
      console.warn('[secureStorage] Fallo al eliminar de Keyring del SO:', err);
    }
    sessionStorage.removeItem(DEV_SESSION_KEY);
    localStorage.removeItem('auth_session_token_fallback');
    localStorage.removeItem('auth_user');
  },
};
