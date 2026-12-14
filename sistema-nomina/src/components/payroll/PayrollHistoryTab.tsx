import React, { useState, useEffect, useMemo, lazy, Suspense } from 'react';
import axios from 'axios';
import { NominaItem } from '../../types/nomina';
import { PayrollHistoryDetail } from './PayrollHistoryDetail';
import { FormSelect } from '../common/FormSelect';
import { SearchInput } from '../common/SearchInput';
import { PayrollHistorySummaryTable } from './PayrollHistorySummaryTable';
import { PayrollHistorySearchResultsTable } from './PayrollHistorySearchResultsTable';
import { Calendar, Filter, Gift, Layers, RefreshCw } from 'lucide-react';
import { ENDPOINTS } from '../../config/api';
import { useDebounce } from '../../hooks/useDebounce';

const PDFPaystubModal = lazy(() =>
  import('./PDFPaystubModal').then((m) => ({ default: m.PDFPaystubModal }))
);

interface PayrollHistoryTabProps {
  isActive: boolean;
}

export const PayrollHistoryTab: React.FC<PayrollHistoryTabProps> = ({ isActive }) => {
  const [historyRecords, setHistoryRecords] = useState<any[]>([]);
  const [loadingHistory, setLoadingHistory] = useState<boolean>(false);
  const [historySearchTerm, setHistorySearchTerm] = useState<string>('');
  const debouncedHistorySearch = useDebounce(historySearchTerm, 300);
  const [selectedYear, setSelectedYear] = useState<string>(new Date().getFullYear().toString());
  const [selectedMonth, setSelectedMonth] = useState<string>('TODOS');
  const [selectedQuincena, setSelectedQuincena] = useState<string>('TODAS');
  const [onlyRegalias, setOnlyRegalias] = useState<boolean>(false);

  const [periodosOptions, setPeriodosOptions] = useState<{ anios: any[]; meses: any[]; quincenas: any[] }>({
    anios: [],
    meses: [],
    quincenas: [],
  });

  const [selectedPeriod, setSelectedPeriod] = useState<any | null>(null);
  const [selectedPdfItem, setSelectedPdfItem] = useState<NominaItem | null>(null);

  useEffect(() => {
    axios.get(`${ENDPOINTS.CONFIG}/periodos-disponibles`)
      .then((res) => setPeriodosOptions(res.data))
      .catch(() => {});
  }, []);

  const fetchHistoryRecords = async (signal?: AbortSignal) => {
    setLoadingHistory(true);
    try {
      const searchParam = debouncedHistorySearch.trim();
      const res = await axios.get(`${ENDPOINTS.NOMINA}/historico`, {
        params: {
          anio: selectedYear,
          mes: selectedMonth === 'TODOS' ? null : selectedMonth,
          quincena: onlyRegalias ? 'RP' : selectedQuincena === 'TODAS' ? null : selectedQuincena,
          search: searchParam !== '' ? searchParam : null,
        },
        signal,
      });
      setHistoryRecords(res.data);
    } catch (err) {
      if (!axios.isCancel(err)) {
        console.error('Error al consultar el histórico:', err);
      }
    } finally {
      if (!signal?.aborted) {
        setLoadingHistory(false);
      }
    }
  };

  useEffect(() => {
    if (!isActive) return;
    const controller = new AbortController();
    fetchHistoryRecords(controller.signal);
    return () => controller.abort();
  }, [isActive, selectedYear, selectedMonth, selectedQuincena, onlyRegalias, debouncedHistorySearch]);

  const isSearching = Boolean(historySearchTerm && historySearchTerm.trim() !== '');

  const matchingDetalles = useMemo(() => {
    if (!isSearching) return [];
    const term = historySearchTerm.toLowerCase().trim();
    const isShortCode = term.length <= 3 && !term.includes('-');

    const results: any[] = [];
    historyRecords.forEach((periodo: any) => {
      periodo.detalles?.forEach((det: any) => {
        const matchesCode = det.codigoEmpleado?.toLowerCase().includes(term);
        const matchesName = det.nombreEmpleadoSnapshot?.toLowerCase().includes(term);
        const matchesEmail = det.emailDestinatario?.toLowerCase().includes(term);
        const matchesCedula = !isShortCode && det.cedulaSnapshot?.toLowerCase().includes(term);

        if (matchesCode || matchesName || matchesEmail || matchesCedula) {
          results.push({
            ...det,
            periodoId: periodo.id,
            conceptoPeriodo: periodo.concepto,
            quincenaPeriodo: periodo.quincena,
            mesPeriodo: periodo.mes,
            fechaProcesado: periodo.fechaProcesado,
          });
        }
      });
    });
    return results;
  }, [historyRecords, historySearchTerm, isSearching]);

  return (
    <div className="space-y-6">
      {selectedPeriod ? (
        <PayrollHistoryDetail
          period={selectedPeriod}
          onBack={() => setSelectedPeriod(null)}
          onSelectPdfItem={(item) => setSelectedPdfItem(item)}
        />
      ) : (
        <>
          <div className="space-y-4">
            <div className="bg-white border border-slate-200/70 rounded-[22px] p-4 shadow-xs">
              <SearchInput
                value={historySearchTerm}
                onChange={setHistorySearchTerm}
                placeholder={
                  onlyRegalias
                    ? 'Buscar por código (ej: 001), nombre o correo en las regalías pascuales...'
                    : 'Buscar por código (ej: 001), nombre o correo a través de todas las quincenas...'
                }
              />
            </div>

            <div className="px-1 py-0.5 flex flex-col sm:flex-row items-stretch sm:items-center justify-between gap-3">
              <div className="flex flex-wrap items-center gap-2.5">
                <FormSelect
                  options={periodosOptions.anios}
                  value={selectedYear}
                  onChange={setSelectedYear}
                  icon={<Calendar className="w-3.5 h-3.5 text-slate-400" />}
                />

                <FormSelect
                  options={periodosOptions.meses}
                  value={selectedMonth}
                  onChange={setSelectedMonth}
                  icon={<Filter className="w-3.5 h-3.5 text-slate-400" />}
                />

                <FormSelect
                  options={periodosOptions.quincenas.filter((q) => q.value !== 'RP')}
                  value={selectedQuincena}
                  onChange={(value) => {
                    setOnlyRegalias(false);
                    setSelectedQuincena(value);
                  }}
                  icon={<Layers className="w-3.5 h-3.5 text-slate-400" />}
                />

                <button
                  type="button"
                  onClick={() => setOnlyRegalias((prev) => !prev)}
                  aria-pressed={onlyRegalias}
                  className={`inline-flex items-center gap-2 px-3.5 py-2 rounded-xl text-xs font-bold border shadow-sm cursor-pointer focus:outline-none transition-all ${
                    onlyRegalias
                      ? 'bg-emerald-50 border-emerald-500 text-emerald-700'
                      : 'bg-slate-50 hover:bg-slate-100 border-slate-200 text-slate-800'
                  }`}
                >
                  <Gift className={`w-3.5 h-3.5 ${onlyRegalias ? 'text-emerald-600' : 'text-slate-400'}`} />
                  Solo Regalías
                </button>
              </div>

              <button
                onClick={() => fetchHistoryRecords()}
                className="px-5 py-2 bg-slate-900 hover:bg-slate-800 text-white text-xs font-bold rounded-xl transition-all flex items-center justify-center gap-2 cursor-pointer shadow-xs active:scale-98 shrink-0"
              >
                <RefreshCw className={`w-3.5 h-3.5 text-emerald-400 ${loadingHistory ? 'animate-spin' : ''}`} />
                Consultar
              </button>
            </div>
          </div>

          <div className="bg-white border border-slate-200/80 rounded-2xl p-6 shadow-sm">
            {isSearching ? (
              <PayrollHistorySearchResultsTable
                detalles={matchingDetalles}
                searchTerm={historySearchTerm}
                onSelectPdfItem={setSelectedPdfItem}
              />
            ) : (
              <PayrollHistorySummaryTable
                records={historyRecords}
                onSelectPeriod={setSelectedPeriod}
                emptyMessage={
                  onlyRegalias ? 'No hay regalías pascuales guardadas para este período' : undefined
                }
              />
            )}
          </div>
        </>
      )}

      {selectedPdfItem !== null && (
        <Suspense fallback={null}>
          <PDFPaystubModal
            isOpen={selectedPdfItem !== null}
            onClose={() => setSelectedPdfItem(null)}
            item={selectedPdfItem}
            conceptoPeriodo={selectedPeriod?.concepto}
          />
        </Suspense>
      )}
    </div>
  );
};
