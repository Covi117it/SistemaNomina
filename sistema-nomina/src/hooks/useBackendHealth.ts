import { useState, useEffect, useCallback, useRef } from 'react';
import axios from 'axios';
import { API_URL } from '../config/api';

const INITIAL_DELAY_MS = 1000;
const MAX_DELAY_MS = 8000;
const REQUEST_TIMEOUT_MS = 4000;
const MAX_ATTEMPTS = 12; // ~60s totales con backoff exponencial (ideal para cold start en Render)

export function useBackendHealth() {
  const [isBackendReady, setIsBackendReady] = useState(false);
  const [statusMessage, setStatusMessage] = useState('Conectando con el servidor y la base de datos...');
  const [isTimeout, setIsTimeout] = useState(false);
  const [retryCycle, setRetryCycle] = useState(0);

  const isInFlightRef = useRef(false);

  const checkBackend = useCallback(async (signal: AbortSignal): Promise<boolean> => {
    try {
      const res = await axios.get(`${API_URL}/api/health`, {
        timeout: REQUEST_TIMEOUT_MS,
        signal,
      });

      if (res.status === 200) {
        if (res.data?.database === 'Connected' || res.data?.status === 'Online') {
          setStatusMessage('Servidor y base de datos listos.');
          setIsBackendReady(true);
          return true;
        }
        setStatusMessage('El servidor está en línea. Esperando a que la base de datos complete la inicialización...');
        return false;
      }
      return false;
    } catch (err: any) {
      if (axios.isCancel(err) || signal.aborted) {
        return false;
      }
      if (err.response?.status === 503) {
        setStatusMessage('Servidor detectado. Inicializando conexión con la base de datos...');
      } else {
        setStatusMessage('Esperando a que el backend y la base de datos inicien...');
      }
      return false;
    }
  }, []);

  useEffect(() => {
    if (isBackendReady) return;

    let cancelled = false;
    let attempts = 0;
    let timeoutId: ReturnType<typeof setTimeout> | null = null;
    const controller = new AbortController();

    const clearTimer = () => {
      if (timeoutId !== null) {
        clearTimeout(timeoutId);
        timeoutId = null;
      }
    };

    const scheduleNext = (delayMs: number) => {
      if (cancelled) return;
      clearTimer();
      timeoutId = setTimeout(runPoll, delayMs);
    };

    const runPoll = async () => {
      if (cancelled || isInFlightRef.current) return;

      // Pausar polling si la ventana/pestaña está oculta
      if (document.visibilityState === 'hidden') return;

      isInFlightRef.current = true;
      attempts++;

      let ready = false;
      try {
        ready = await checkBackend(controller.signal);
      } finally {
        isInFlightRef.current = false;
      }

      if (cancelled || ready) return;

      if (attempts >= MAX_ATTEMPTS) {
        // Freno total al alcanzar el límite (sin seguir disparando en segundo plano)
        setIsTimeout(true);
        return;
      }

      // Backoff exponencial: 1s -> 2s -> 4s -> 8s (tope)
      const nextDelay = Math.min(INITIAL_DELAY_MS * Math.pow(2, attempts - 1), MAX_DELAY_MS);
      scheduleNext(nextDelay);
    };

    const handleVisibilityChange = () => {
      if (document.visibilityState === 'visible' && !cancelled && attempts < MAX_ATTEMPTS) {
        runPoll();
      }
    };

    document.addEventListener('visibilitychange', handleVisibilityChange);
    runPoll();

    return () => {
      cancelled = true;
      clearTimer();
      controller.abort();
      document.removeEventListener('visibilitychange', handleVisibilityChange);
    };
  }, [checkBackend, isBackendReady, retryCycle]);

  const retryConnection = useCallback(() => {
    setIsTimeout(false);
    setStatusMessage('Reintentando conexión...');
    setRetryCycle((prev) => prev + 1);
  }, []);

  return { isBackendReady, statusMessage, isTimeout, retryConnection };
}