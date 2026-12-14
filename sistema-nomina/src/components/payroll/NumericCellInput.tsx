import React, { useEffect, useRef, useState } from 'react';

interface NumericCellInputProps {
  value: number;
  onCommit: (value: number) => void;
  className?: string;
  ariaLabel?: string;
}

const formatDisplayValue = (num: number): string => {
  const safe = Number.isFinite(num) ? num : 0;
  return safe.toLocaleString('en-US', {
    minimumFractionDigits: 2,
    maximumFractionDigits: 2,
  });
};

export const NumericCellInput: React.FC<NumericCellInputProps> = ({
  value,
  onCommit,
  className = '',
  ariaLabel,
}) => {
  const inputRef = useRef<HTMLInputElement>(null);
  const skipCommitRef = useRef<boolean>(false);
  const [isFocused, setIsFocused] = useState<boolean>(false);
  const [draft, setDraft] = useState<string>('');

  useEffect(() => {
    if (isFocused && inputRef.current) {
      inputRef.current.select();
    }
  }, [isFocused]);

  const handleFocus = () => {
    skipCommitRef.current = false;
    const numeric = Number.isFinite(value) ? value : 0;
    setDraft(numeric === 0 ? '' : String(numeric));
    setIsFocused(true);
  };

  const handleChange = (e: React.ChangeEvent<HTMLInputElement>) => {
    const normalized = e.target.value.replace(/,/g, '.');
    if (/^\d*\.?\d{0,2}$/.test(normalized)) {
      setDraft(normalized);
    }
  };

  const handleBlur = () => {
    setIsFocused(false);
    if (skipCommitRef.current) {
      skipCommitRef.current = false;
      return;
    }
    const parsed = parseFloat(draft);
    const nextValue = Number.isFinite(parsed) && parsed >= 0
      ? Math.round(parsed * 100) / 100
      : 0;
    if (nextValue !== value) {
      onCommit(nextValue);
    }
  };

  const handleKeyDown = (e: React.KeyboardEvent<HTMLInputElement>) => {
    if (e.key === 'Enter') {
      e.currentTarget.blur();
    } else if (e.key === 'Escape') {
      skipCommitRef.current = true;
      e.currentTarget.blur();
    }
  };

  return (
    <input
      ref={inputRef}
      type="text"
      inputMode="decimal"
      aria-label={ariaLabel}
      value={isFocused ? draft : formatDisplayValue(value)}
      onFocus={handleFocus}
      onChange={handleChange}
      onBlur={handleBlur}
      onKeyDown={handleKeyDown}
      placeholder="0.00"
      className={`w-24 xl:w-28 bg-slate-50 hover:bg-slate-100/80 border border-slate-200 rounded-xl px-2 py-1.5 font-mono text-xs text-right focus:bg-white focus:border-emerald-500 focus:ring-2 focus:ring-emerald-500/15 focus:outline-none transition-all ${className}`}
    />
  );
};
