const LABELS_PERIODO: Record<string, string> = {
  '1Q': 'Primera Quincena',
  '2Q': 'Segunda Quincena',
};

export const getConceptoActualSugerido = (quincena?: string, mes?: number): string => {
  const hoy = new Date();
  const mesVal = mes || (hoy.getMonth() + 1);
  const quincenaVal = (quincena || (hoy.getDate() <= 15 ? '1Q' : '2Q')).toUpperCase();

  const nombresMeses = [
    'Enero', 'Febrero', 'Marzo', 'Abril', 'Mayo', 'Junio',
    'Julio', 'Agosto', 'Septiembre', 'Octubre', 'Noviembre', 'Diciembre'
  ];

  const nombreMes = nombresMeses[mesVal - 1] || 'Enero';
  const etiqueta = LABELS_PERIODO[quincenaVal] || quincenaVal;

  return `${etiqueta} de ${nombreMes} ${hoy.getFullYear()}`;
};