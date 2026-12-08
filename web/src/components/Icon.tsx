/** Line icons drawn on a 24-unit grid with the current text colour; decorative unless a label is given. */
const paths = {
  sun: 'M12 8a4 4 0 1 0 0 8a4 4 0 1 0 0-8zM12 2v2M12 20v2M4.9 4.9l1.4 1.4M17.7 17.7l1.4 1.4M2 12h2M20 12h2M4.9 19.1l1.4-1.4M17.7 6.3l1.4-1.4',
  moon: 'M20 14.5A8 8 0 0 1 9.5 4a8 8 0 1 0 10.5 10.5z',
  monitor: 'M3 5h18v11H3zM8 20h8M12 16v4',
  check: 'M5 12.5l4.5 4.5L19 7.5',
  circle: 'M12 5a7 7 0 1 0 0 14a7 7 0 1 0 0-14z',
  eye: 'M2.5 12s3.5-6.5 9.5-6.5S21.5 12 21.5 12 18 18.5 12 18.5 2.5 12 2.5 12zM12 9.5a2.5 2.5 0 1 0 0 5a2.5 2.5 0 1 0 0-5z',
  diamond: 'M12 4l8 8-8 8-8-8z',
  close: 'M6 6l12 12M18 6L6 18',
  chevron: 'M9 6l6 6-6 6',
  arrow: 'M5 12h14M13 6l6 6-6 6',
  graph: 'M6 4a2.5 2.5 0 1 0 0 5a2.5 2.5 0 1 0 0-5zM18 6a2.5 2.5 0 1 0 0 5a2.5 2.5 0 1 0 0-5zM9 15.5a2.5 2.5 0 1 0 0 5a2.5 2.5 0 1 0 0-5zM8.4 7l7.2 1M7 8.8l1.5 7M16.5 10.5l-5.6 6',
  download: 'M12 4v11M7 10.5l5 5 5-5M5 20h14',
  sparkle: 'M12 3l1.8 5.2L19 10l-5.2 1.8L12 17l-1.8-5.2L5 10l5.2-1.8zM18.5 15.5l.8 2.2 2.2.8-2.2.8-.8 2.2-.8-2.2-2.2-.8 2.2-.8z',
  plug: 'M9 3v4M15 3v4M7 7h10v4a5 5 0 0 1-10 0zM12 16v5',
  plus: 'M12 5v14M5 12h14',
  minus: 'M5 12h14',
  fit: 'M4 9V4h5M20 9V4h-5M4 15v5h5M20 15v5h-5',
  reset: 'M4 12a8 8 0 1 0 2.4-5.7L4 8.5M4 4v4.5h4.5',
  search: 'M11 4a7 7 0 1 0 0 14a7 7 0 1 0 0-14zM20 20l-4-4',
  list: 'M9 6h11M9 12h11M9 18h11M4.5 6h.01M4.5 12h.01M4.5 18h.01',
  more: 'M5 10.8a1.2 1.2 0 1 0 0 2.4a1.2 1.2 0 1 0 0-2.4zM12 10.8a1.2 1.2 0 1 0 0 2.4a1.2 1.2 0 1 0 0-2.4zM19 10.8a1.2 1.2 0 1 0 0 2.4a1.2 1.2 0 1 0 0-2.4z',
  panel: 'M4 5h16v14H4zM14 5v14',
  steps: 'M9 6h11M9 12h11M9 18h11M4 5.5l1 1 2-2M4 11.5l1 1 2-2M4.5 18h.01',
  wand: 'M4 20L15 9M14 4v3M17.5 5.5l-2 2M20 10h-3M12.5 6.5l5 5',
  tag: 'M3.5 12.5V4h8.5l8.5 8.5-8.5 8.5zM8 7.5a1 1 0 1 0 0 2a1 1 0 1 0 0-2z',
  chart: 'M4 20h16M7 16v-5M12 16V6M17 16v-8',
  message: 'M4 5h16v11H9l-5 4z',
  bolt: 'M13 3L5 13.5h6L10 21l8-10.5h-6z',
} as const;

export type IconName = keyof typeof paths;

interface IconProps {
  name: IconName;
  /** An accessible name; without one the icon is hidden from assistive technology. */
  label?: string;
  size?: number;
}

export function Icon({ name, label, size = 16 }: IconProps) {
  return (
    <svg
      className="icon"
      width={size}
      height={size}
      viewBox="0 0 24 24"
      fill="none"
      stroke="currentColor"
      strokeWidth={1.8}
      strokeLinecap="round"
      strokeLinejoin="round"
      role={label ? 'img' : undefined}
      aria-label={label}
      aria-hidden={label ? undefined : true}
      focusable="false"
    >
      <path d={paths[name]} />
    </svg>
  );
}
