import React from 'react';
import { NominaItem } from '../../types/nomina';
import { AlertTriangle, ShieldCheck, FileText } from 'lucide-react';
import { isUnregisteredEmployee } from '../../utils/nominaHelpers';
import { NumericCellInput } from './NumericCellInput';

interface StagingTableRowsProps {
  items: NominaItem[];
  onUpdateItem: (index: number, field: keyof NominaItem, value: any) => void;
  onSelectPdfItem: (item: NominaItem) => void;
  simplifiedAmountMode?: boolean;
  amountLabel?: string;
}

export const StagingTableRows: React.FC<StagingTableRowsProps> = ({
  items,
  onUpdateItem,
  onSelectPdfItem,
  simplifiedAmountMode = false,
  amountLabel = 'Neto a Pagar',
}) => {
  return (
    <div className="overflow-x-auto">
      <table className="w-full text-left text-xs text-slate-700">
        <thead className="bg-slate-50 text-slate-500 uppercase text-[11px] font-bold tracking-wider sticky top-0 border-b border-slate-200 z-10">
          <tr>
            <th className="py-3 px-2 whitespace-nowrap">Cruce BD</th>
            <th className="py-3 px-2 whitespace-nowrap">Código</th>
            <th className="py-3 px-2">Empleado</th>
            <th className="py-3 px-2">Puesto</th>
            <th className="py-3 px-2">Correo Destinatario</th>
            {!simplifiedAmountMode && (
              <>
                <th className="py-3 px-2 text-right whitespace-nowrap">Sueldo Base</th>
                <th className="py-3 px-2 text-right whitespace-nowrap">Total Devengado</th>
                <th className="py-3 px-2 text-right">Total Deducciones</th>
              </>
            )}
            <th className="py-3 px-2 text-right whitespace-nowrap">{amountLabel}</th>
            <th className="py-3 px-2 text-center whitespace-nowrap sticky right-0 bg-slate-50">Volante</th>
          </tr>
        </thead>
        <tbody className="divide-y divide-slate-100 bg-white">
            {(items || []).map((item: NominaItem, idx: number) => {
            const esInexistente = isUnregisteredEmployee(item);
            return (
              <tr
                key={idx}
                className={`transition-colors ${
                  esInexistente ? 'bg-rose-50/40 hover:bg-rose-100/50' : 'hover:bg-slate-50/70'
                }`}
              >
                <td className="py-2.5 px-2 whitespace-nowrap">
                  {esInexistente ? (
                    <span className="px-2 py-0.5 bg-rose-100 text-rose-800 text-[10px] font-extrabold rounded-full inline-flex items-center gap-1">
                      <AlertTriangle className="w-3 h-3 text-rose-600" />
                      No Existe
                    </span>
                  ) : item.eStatusEmpleado === 'INACTIVO' ? (
                    <span className="px-2 py-0.5 bg-amber-100 text-amber-800 border border-amber-200 text-[10px] font-extrabold rounded-full inline-flex items-center gap-1">
                      <AlertTriangle className="w-3 h-3 text-amber-600" />
                      Inactivo
                    </span>
                  ) : (
                    <span className="px-2 py-0.5 bg-emerald-100 text-emerald-800 text-[10px] font-extrabold rounded-full inline-flex items-center gap-1">
                      <ShieldCheck className="w-3 h-3 text-emerald-600" />
                      Registrado
                    </span>
                  )}
                </td>

              <td className="py-2.5 px-2 font-mono font-bold text-emerald-600 whitespace-nowrap">
                {item.codigoEmpleado}
              </td>

              <td className="py-2.5 px-2 font-bold text-slate-900">
                {item.nombreEmpleado || '-'}
              </td>

              <td className="py-2.5 px-2 text-slate-500 font-medium">
                {item.puestoEmpleado || '-'}
              </td>

              <td className="py-1.5 px-2">
                <input
                  type="email"
                  placeholder="empleado@empresa.com"
                  value={item.emailDestinatario || ''}
                  onChange={(e) => onUpdateItem(idx, 'emailDestinatario' as any, e.target.value)}
                  className="w-36 xl:w-44 bg-slate-50 hover:bg-slate-100/80 border border-slate-200 rounded-xl px-2.5 py-1 text-slate-800 text-xs font-medium focus:bg-white focus:border-emerald-500 focus:outline-none transition-all"
                />
              </td>

              {!simplifiedAmountMode && (
                <>
                  <td className="py-1.5 px-2 text-right">
                    <NumericCellInput
                      ariaLabel="Sueldo Base"
                      value={item.sueldoBase}
                      onCommit={(val) => onUpdateItem(idx, 'sueldoBase', val)}
                      className="text-slate-800 font-semibold"
                    />
                  </td>

                  <td className="py-1.5 px-2 text-right">
                    <NumericCellInput
                      ariaLabel="Total Devengado"
                      value={item.totalDevengado}
                      onCommit={(val) => onUpdateItem(idx, 'totalDevengado', val)}
                      className="text-slate-900 font-bold"
                    />
                  </td>

                  <td className="py-1.5 px-2 text-right">
                    <NumericCellInput
                      ariaLabel="Total Deducciones"
                      value={item.totalDeducciones}
                      onCommit={(val) => onUpdateItem(idx, 'totalDeducciones', val)}
                      className="text-slate-800 font-semibold"
                    />
                  </td>
                </>
              )}

              <td className="py-1.5 px-2 text-right">
                <NumericCellInput
                  ariaLabel={amountLabel}
                  value={simplifiedAmountMode ? item.sueldoBase : item.netoAPagar}
                  onCommit={(val) =>
                    onUpdateItem(idx, simplifiedAmountMode ? 'sueldoBase' : 'netoAPagar', val)
                  }
                  className={`${
                    (simplifiedAmountMode ? item.sueldoBase : item.netoAPagar) < 0
                      ? 'text-rose-600'
                      : 'text-emerald-700'
                  } font-bold`}
                />
              </td>

              <td className={`py-2.5 px-2 text-center sticky right-0 ${esInexistente ? 'bg-rose-50' : 'bg-white'}`}>
                <button
                  onClick={() => onSelectPdfItem(item)}
                  className="px-2.5 py-1 bg-emerald-50 hover:bg-emerald-100 text-emerald-700 border border-emerald-200 text-[11px] font-bold rounded-xl transition-all inline-flex items-center gap-1.5 whitespace-nowrap cursor-pointer mx-auto"
                >
                  <FileText className="w-3.5 h-3.5 text-emerald-600 shrink-0" />
                  Ver PDF
                </button>
              </td>
 </tr>
      );
        })}
      </tbody>
     </table>
   </div>
 );
 };