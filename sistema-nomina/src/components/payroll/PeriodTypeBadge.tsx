import React from 'react';

interface PeriodTypeBadgeProps {
  quincena?: string;
}

export const PeriodTypeBadge: React.FC<PeriodTypeBadgeProps> = ({ quincena = '1Q' }) => {
  const code = quincena.toUpperCase();
  const isRegalia = code === 'RP';
  const isFirst = code === '1Q';

  const badgeStyle = isRegalia
    ? 'bg-amber-50 text-amber-800 border-amber-200'
    : isFirst
      ? 'bg-emerald-50 text-emerald-700 border-emerald-200'
      : 'bg-sky-50 text-sky-700 border-sky-200';

  return (
    <span className={`px-2 py-0.5 text-[10px] font-extrabold rounded-full border ${badgeStyle}`}>
      {isRegalia ? 'Regalía Pascual' : code}
    </span>
  );
};
