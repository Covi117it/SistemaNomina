import React, { useState } from 'react';
import { RefreshCw, FileSpreadsheet } from 'lucide-react';
import { SearchInput } from '../common/SearchInput';
import { PillFilterGroup, PillOption } from '../common/PillFilterGroup';
import { ENDPOINTS } from '../../config/api';
import { downloadAuthenticatedFile } from '../../utils/fileDownload';

interface EmployeeToolbarProps {
  searchTerm: string;
  onSearchChange: (term: string) => void;
  statusFilter: 'TODOS' | 'ACTIVO' | 'INACTIVO';
  onStatusFilterChange: (status: 'TODOS' | 'ACTIVO' | 'INACTIVO') => void;
  onRefresh: () => void;
  loading: boolean;
  total?: number;
  activos?: number;
  inactivos?: number;
}

export const EmployeeToolbar: React.FC<EmployeeToolbarProps> = ({
  searchTerm,
  onSearchChange,
  statusFilter,
  onStatusFilterChange,
  onRefresh,
  loading,
  total,
  activos,
  inactivos,
}) => {
  const [exporting, setExporting] = useState(false);

  const handleExportExcel = async () => {
    setExporting(true);
    try {
      await downloadAuthenticatedFile(
        `${ENDPOINTS.EMPLEADOS}/exportar-excel`,
        'Catalogo_Empleados.xlsx'
      );
    } catch {
      alert('Error al exportar el catálogo de empleados a Excel.');
    } finally {
      setExporting(false);
    }
  };

  const filterOptions: PillOption<'TODOS' | 'ACTIVO' | 'INACTIVO'>[] = [
    { key: 'TODOS', label: 'Todos', count: total },
    { key: 'ACTIVO', label: 'Activos', count: activos },
    { key: 'INACTIVO', label: 'Inactivos', count: inactivos },
  ];

  return (
    <div className="space-y-4">
      {/* Search Input box */}
      <div className="bg-white border border-slate-200/70 rounded-[22px] p-4 flex items-center justify-between gap-3 shadow-xs">
        <div className="flex-1">
          <SearchInput
            value={searchTerm}
            onChange={onSearchChange}
            placeholder="Buscar empleado por nombre, cédula, código, puesto..."
          />
        </div>
        <div className="flex items-center gap-2 shrink-0">
          <button
            type="button"
            onClick={handleExportExcel}
            disabled={exporting}
            className="px-3.5 py-2.5 bg-emerald-600 hover:bg-emerald-700 disabled:opacity-60 text-white text-xs font-bold rounded-xl transition-all flex items-center gap-2 cursor-pointer shadow-xs shrink-0"
            title="Exportar catálogo completo de empleados a Excel (.xlsx)"
          >
            <FileSpreadsheet className="w-4 h-4 text-white" />
            {exporting ? 'Exportando...' : 'Exportar Excel'}
          </button>
          <button
            onClick={onRefresh}
            className="p-2.5 bg-[#10b981] hover:bg-[#059669] text-white rounded-full transition-all cursor-pointer shadow-xs focus:outline-none shrink-0"
            title="Actualizar datos"
          >
            <RefreshCw className={`w-3.5 h-3.5 text-white ${loading ? 'animate-spin' : ''}`} />
          </button>
        </div>
      </div>

      {/* Pill Filter Row (Fila propia limpia debajo de la búsqueda) */}
      <div className="px-1 py-0.5">
        <PillFilterGroup<'TODOS' | 'ACTIVO' | 'INACTIVO'>
          title="Empleados"
          options={filterOptions}
          value={statusFilter}
          onChange={onStatusFilterChange}
        />
      </div>
    </div>
  );
};