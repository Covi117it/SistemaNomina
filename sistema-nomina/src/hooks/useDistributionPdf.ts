import { useState, useEffect, useMemo } from 'react';
import axios from 'axios';
import Swal from 'sweetalert2';
import { NominaItem } from '../types/nomina';
import { ExtendedNominaItem } from '../components/payroll/DistributionTable';
import { ENDPOINTS } from '../config/api';
import { payrollApi } from '../service/api/payrollApi';
import { isUnregisteredEmployee, mapDetalleToNominaItem } from '../utils/nominaHelpers';
import { isRegaliaPascual } from '../utils/periodHelper';
import { escapeHtml } from '../utils/htmlSanitizer';

export const useDistributionPdf = (items: NominaItem[] = [], conceptoPeriodo: string = '') => {
  const [sending, setSending] = useState(false);
  const [loadingHistoric, setLoadingHistoric] = useState(false);
  const [showSmtpModal, setShowSmtpModal] = useState(false);
  const [dispatchResult, setDispatchResult] = useState<{ exitosos: number; fallidos: number } | null>(null);
  const [localItems, setLocalItems] = useState<ExtendedNominaItem[]>(items || []);
  const [periodoNombre, setPeriodoNombre] = useState<string>(conceptoPeriodo);
  const [searchTerm, setSearchTerm] = useState('');
  const [distributionFilter, setDistributionFilter] = useState<'TODOS' | 'INCLUIDOS' | 'EXCLUIDOS'>('TODOS');
  const [periodosHistoricos, setPeriodosHistoricos] = useState<any[]>([]);
  const [selectedPeriodoId, setSelectedPeriodoId] = useState<number | null>(null);

  useEffect(() => {
    if (!conceptoPeriodo) {
      payrollApi.fetchPeriodoSugerido().then((res) => {
        if (res?.concepto) setPeriodoNombre(res.concepto);
      }).catch(() => {});
    }
  }, [conceptoPeriodo]);

  const cargarDetallesPeriodo = (periodo: any) => {
    setPeriodoNombre(periodo.concepto || conceptoPeriodo);
    if (periodo.detalles) {
      const mappedItems: ExtendedNominaItem[] = periodo.detalles
        .map((det: any) => ({
          ...mapDetalleToNominaItem(det, periodo.quincena),
          puestoEmpleado: det.puestoEmpleado || '',
          excluido: false,
        }))
        .sort((a: ExtendedNominaItem, b: ExtendedNominaItem) =>
          (a.codigoEmpleado || '').localeCompare(b.codigoEmpleado || '', undefined, { numeric: true, sensitivity: 'base' })
        );
      setLocalItems(mappedItems);
    }
  };

  useEffect(() => {
    let isMounted = true;
    if (items && items.length > 0) {
      setLocalItems(items.map((i) => ({ ...i, excluido: false })));
      setLoadingHistoric(false);
    } else {
      setLoadingHistoric(true);
      axios.get(`${ENDPOINTS.NOMINA}/historico`)
        .then((res) => {
          if (!isMounted) return;
          if (res.data && res.data.length > 0) {
            setPeriodosHistoricos(res.data);
            const pInicial = res.data[0];
            setSelectedPeriodoId(pInicial.id);
            cargarDetallesPeriodo(pInicial);
          } else {
            setLocalItems([]);
          }
        })
        .catch((err) => {
          console.error('Error cargando volantes históricos:', err);
        })
        .finally(() => {
          if (isMounted) setLoadingHistoric(false);
        });
    }
    return () => {
      isMounted = false;
    };
  }, [items?.length]);

  const handleUpdateEmail = (codigoEmpleado: string, newEmail: string) => {
    setLocalItems((prev) =>
      prev.map((item) =>
        item.codigoEmpleado === codigoEmpleado ? { ...item, emailDestinatario: newEmail } : item
      )
    );
  };

  const handleToggleExclude = (codigoEmpleado: string, exclude: boolean) => {
    setLocalItems((prev) =>
      prev.map((item) =>
        item.codigoEmpleado === codigoEmpleado ? { ...item, excluido: exclude } : item
      )
    );
  };

  const safeItems = useMemo(() => localItems || [], [localItems]);

  const activeItems = useMemo(
    () => safeItems.filter((i) => !i.excluido),
    [safeItems]
  );

  const excludedItemsCount = safeItems.length - activeItems.length;

  const filteredItems = useMemo(() => {
    const term = searchTerm.toLowerCase().trim();
    return safeItems.filter((i) => {
      if (distributionFilter === 'INCLUIDOS' && i.excluido) return false;
      if (distributionFilter === 'EXCLUIDOS' && !i.excluido) return false;

      if (!term) return true;
      const codigo = (i.codigoEmpleado || '').toLowerCase();
      const nombre = (i.nombreEmpleado || '').toLowerCase();
      const puesto = (i.puestoEmpleado || '').toLowerCase();
      const email = (i.emailDestinatario || '').toLowerCase();

      return (
        codigo.includes(term) ||
        nombre.includes(term) ||
        puesto.includes(term) ||
        email.includes(term)
      );
    });
  }, [safeItems, distributionFilter, searchTerm]);

  const { validEmailsCount, totalMonto } = useMemo(() => {
    let validEmails = 0;
    let total = 0;
    for (const i of activeItems) {
      if (i.emailDestinatario && i.emailDestinatario.includes('@')) validEmails++;
      total += i.netoAPagar || 0;
    }
    return { validEmailsCount: validEmails, totalMonto: total };
  }, [activeItems]);

  const esRegalia = isRegaliaPascual(safeItems[0]?.quincena, periodoNombre || conceptoPeriodo);

  const handleSendEmails = async () => {
    if (activeItems.length === 0) return;

    const noRegistrados = activeItems.filter(isUnregisteredEmployee);

    if (noRegistrados.length > 0) {
      const codigosLista = noRegistrados.map((i) => escapeHtml(i.codigoEmpleado)).join(', ');
      Swal.fire({
        title: '¡No se puede realizar el envío masivo!',
        html: `
          <div class="text-left text-xs text-slate-600 space-y-3 pt-2">
            <p class="font-bold text-slate-800 text-sm">
              Existen <span class="text-rose-600 font-extrabold">${noRegistrados.length} empleados</span> en la lista de envío que no están registrados en la Base de Datos:
            </p>
            <div class="p-3 bg-rose-50 border border-rose-200 rounded-xl font-mono text-rose-800 font-bold text-xs tracking-wide">
              Códigos: ${codigosLista}
            </div>
            <p class="text-slate-500 font-medium leading-relaxed">
              Debe registrar a estos empleados en el catálogo antes de poder despachar los volantes de pago por correo.
            </p>
          </div>
        `,
        icon: 'error',
        confirmButtonText: 'Entendido',
        confirmButtonColor: '#10b981',
        customClass: {
          popup: 'rounded-2xl shadow-2xl border border-slate-200 font-sans p-6',
          title: 'text-lg font-extrabold text-slate-900',
        },
      });
      return;
    }

    setSending(true);
    setDispatchResult(null);

    try {
      const payload = {
        items: activeItems,
        conceptoPeriodo: periodoNombre,
      };

      const res = await axios.post(`${ENDPOINTS.NOMINA}/enviar-volantes-correo`, payload);
      setDispatchResult({
        exitosos: typeof res.data?.exitosos === 'number' ? res.data.exitosos : 0,
        fallidos: res.data?.fallidos || 0,
      });
    } catch (err: any) {
      const msg = err.response?.data?.mensaje || 'Error al conectar con el servidor SMTP de correo.';
      alert(msg);
    } finally {
      setSending(false);
    }
  };

  return {
    sending,
    loadingHistoric,
    showSmtpModal,
    setShowSmtpModal,
    dispatchResult,
    periodoNombre,
    searchTerm,
    setSearchTerm,
    distributionFilter,
    setDistributionFilter,
    periodosHistoricos,
    selectedPeriodoId,
    setSelectedPeriodoId,
    cargarDetallesPeriodo,
    safeItems,
    activeItems,
    excludedItemsCount,
    filteredItems,
    validEmailsCount,
    totalMonto,
    esRegalia,
    handleUpdateEmail,
    handleToggleExclude,
    handleSendEmails,
  };
};
