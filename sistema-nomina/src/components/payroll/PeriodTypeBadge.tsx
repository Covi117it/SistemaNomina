import React from 'react';

interface PeriodTypeBadgeProps {
  quincena?: string;
}

export const PeriodTypeBadge: React.FC<PeriodTypeBadgeProps> = ({ quincena = '1Q' }) => {
  const code = quincena.toUpperCase();
  const isFirst = code === '1Q';

  return (
    <span
      className={`px-2 py-0.5 text-[10px] font-extrabold rounded-full border ${
        isFirst
          ? 'bg-emerald-50 text-emerald-700 border-emerald-200'
          : 'bg-sky-50 text-sky-700 border-sky-200'
      }`}
    >
      {code}
    </span>
  );
};
