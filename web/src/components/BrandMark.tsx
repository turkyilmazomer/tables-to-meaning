/** The product's mark: three linked points (a small graph) inside a square (a table). Decorative. */
export function BrandMark({ size = 18 }: { size?: number }) {
  return (
    <svg className="brand-mark" width={size} height={size} viewBox="0 0 18 18" aria-hidden="true" focusable="false">
      <rect x="0.5" y="0.5" width="17" height="17" rx="4" className="brand-mark__tile" />
      <path d="M5.5 6l7 1.5M5.5 6l2 6.5M12.5 7.5l-5 5" className="brand-mark__line" />
      <circle cx="5.5" cy="6" r="1.9" className="brand-mark__node" />
      <circle cx="12.5" cy="7.5" r="1.9" className="brand-mark__node" />
      <circle cx="7.5" cy="12.5" r="1.9" className="brand-mark__node" />
    </svg>
  );
}
