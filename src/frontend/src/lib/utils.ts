import { clsx, type ClassValue } from 'clsx';
import { twMerge } from 'tailwind-merge';

export function cn(...inputs: ClassValue[]) {
  return twMerge(clsx(inputs));
}

export function formatDuration(seconds: number): string {
  if (!seconds || seconds <= 0) return '0:00';
  const m = Math.floor(seconds / 60);
  const s = Math.floor(seconds % 60);
  return `${m}:${s.toString().padStart(2, '0')}`;
}

export function formatPlayTimeHours(seconds: number, lang: 'en' | 'ru' = 'en'): string {
  const hrs = Math.round(seconds / 3600).toLocaleString(lang === 'ru' ? 'ru-RU' : 'en-US');
  return lang === 'ru' ? `${hrs} ч` : `${hrs} h`;
}
