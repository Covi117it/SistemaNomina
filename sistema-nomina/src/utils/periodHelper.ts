const LABELS_PERIODO: Record<string, string> = {
  '1Q': 'Primera Quincena',
  '2Q': 'Segunda Quincena',
  RP: 'Regalía Pascual',
};

export const isRegaliaPascual = (quincena?: string | null, concepto?: string | null): boolean => {
  if (quincena && quincena.trim().toUpperCase() === 'RP') return true;
  if (!concepto) return false;
  const norm = concepto.toUpperCase();
  return (
    norm.includes('REGALÍA') ||
    norm.includes('REGALIA') ||
    norm.includes('NAVIDAD') ||
    norm.includes('NAVIDEÑ') ||
    norm.includes('NAVIDEN') ||
    norm.includes('DOBLE SUELDO') ||
    norm.includes('SALARIO 13') ||
    norm.includes('DECIMOTERCER')
  );
};

export const getConceptoActualSugerido = (quincena?: string, mes?: number): string => {
  const hoy = new Date();
  const mesVal = mes || (hoy.getMonth() + 1);
  const quincenaVal = (quincena || (hoy.getDate() <= 15 ? '1Q' : '2Q')).toUpperCase();

  if (quincenaVal === 'RP') {
    return `Regalía Pascual - Diciembre ${hoy.getFullYear()}`;
  }

  const nombresMeses = [
    'Enero', 'Febrero', 'Marzo', 'Abril', 'Mayo', 'Junio',
    'Julio', 'Agosto', 'Septiembre', 'Octubre', 'Noviembre', 'Diciembre'
  ];

  const nombreMes = nombresMeses[mesVal - 1] || 'Enero';
  const etiqueta = LABELS_PERIODO[quincenaVal] || quincenaVal;

  return `${etiqueta} de ${nombreMes} ${hoy.getFullYear()}`;
};