// Original oni mask emblem. Face uses currentColor; eyes/mouth cut-outs use --oni-eye
// (paper by default, glowing red in demon mode).
export function OniMask({ size = 32, className, testId }: { size?: number; className?: string; testId?: string }) {
  return (
    <svg
      width={size}
      height={size}
      viewBox="0 0 64 64"
      className={className}
      data-testid={testId}
      aria-hidden="true"
    >
      <g fill="currentColor">
        {/* horns */}
        <path d="M15 23 C7 15 7 6 12 1 C13.5 9 18 14 23 17.5 Z" />
        <path d="M49 23 C57 15 57 6 52 1 C50.5 9 46 14 41 17.5 Z" />
        {/* face with angular jaw */}
        <path d="M11 25 C11 14.5 21 9.5 32 9.5 C43 9.5 53 14.5 53 25 L53 35 C53 43 49.5 50 43.5 55.5 L36.5 61.5 L27.5 61.5 L20.5 55.5 C14.5 50 11 43 11 35 Z" />
      </g>
      <g className="oni-eye" fill="var(--oni-eye)">
        {/* forehead mark */}
        <path d="M32 14.5 L34.3 18.8 L32 23 L29.7 18.8 Z" />
        {/* cheek scars */}
        <path d="M13.2 38.2 L19.8 40.6 L19.3 42 L12.9 39.6 Z" />
        <path d="M50.8 38.2 L44.2 40.6 L44.7 42 L51.1 39.6 Z" />
        {/* brows + eyes, angled */}
        <path d="M16.5 29.5 L28.5 33 L27.2 37.6 L18 34.2 Z" />
        <path d="M47.5 29.5 L35.5 33 L36.8 37.6 L46 34.2 Z" />
        {/* nostrils */}
        <path d="M29.5 41 L31.4 43.6 L29 43.6 Z" />
        <path d="M34.5 41 L32.6 43.6 L35 43.6 Z" />
        {/* grin */}
        <path d="M19 46.5 Q32 55 45 46.5 L42.5 52.5 Q32 58.5 21.5 52.5 Z" />
      </g>
      <g fill="currentColor">
        {/* fangs */}
        <path d="M23.5 47.6 L25.6 53.4 L27.6 49 Z" />
        <path d="M40.5 47.6 L38.4 53.4 L36.4 49 Z" />
      </g>
    </svg>
  );
}
