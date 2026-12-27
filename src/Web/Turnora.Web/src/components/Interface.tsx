import { useId, type ReactNode } from 'react'

const paths = {
  arrow: 'M5 12h14m-6-6 6 6-6 6',
  back: 'M19 12H5m6-6-6 6 6 6',
  book: 'M3 5q5-2 9 1 4-3 9-1v14q-5-2-9 1-4-3-9-1zm9 1v14',
  layers: 'm3 8 9-5 9 5-9 5zm0 5 9 5 9-5m-18 5 9 5 9-5',
  clock: 'M12 3a9 9 0 1 0 .01 0M12 7v5l3 2',
  list: 'm3 7 2 2 3-4m3 2h10M3 16l2 2 3-4m3 2h10',
  building: 'M4 21h16M6 21V4h12v17M9 8h1m4 0h1M9 12h1m4 0h1m-4 8v-4h2v4',
  plus: 'M12 5v14M5 12h14',
  exit: 'M10 4H4v16h6m-1-8h12m-5-5 5 5-5 5',
  search: 'M10 3a7 7 0 1 0 .01 0m5 13 5 5',
  check: 'm4 12 5 5L20 6',
  lock: 'M6 10h12v11H6zm3 0V7a3 3 0 0 1 6 0v3',
  edit: 'm4 16 12-12 4 4L8 20l-5 1zm9-9 4 4',
  grid: 'M3 3h7v7H3zm11 0h7v7h-7zM3 14h7v7H3zm11 0h7v7h-7z',
} as const
export function Icon({ name }: { name: keyof typeof paths }) {
  return (
    <svg
      aria-hidden="true"
      viewBox="0 0 24 24"
      className="icon"
      fill="none"
      stroke="currentColor"
      strokeWidth="1.65"
      strokeLinecap="round"
      strokeLinejoin="round"
    >
      <path d={paths[name]} />
    </svg>
  )
}
export function Brand() {
  return (
    <a href="/" className="brand" aria-label="Turnora AI home">
      <span className="mark" aria-hidden="true">
        <i />
        <i />
        <i />
      </span>
      Turnora <span className="ai">AI</span>
    </a>
  )
}
export function Field({
  label,
  error,
  hint,
  children,
}: {
  label: string
  error?: string
  hint?: string
  children: (attrs: { id: string; 'aria-describedby'?: string; 'aria-invalid'?: boolean }) => ReactNode
}) {
  const id = useId()
  return (
    <div className="field">
      <label htmlFor={id}>{label}</label>
      {children({
        id,
        'aria-describedby': error || hint ? id + '-help' : undefined,
        'aria-invalid': !!error,
      })}
      {(error || hint) && (
        <small id={id + '-help'} className={error ? 'invalid' : ''}>
          {error || hint}
        </small>
      )}
    </div>
  )
}
export function Notice({ children, error = false }: { children: ReactNode; error?: boolean }) {
  return (
    <p className={'notice ' + (error ? 'danger' : '')} role={error ? 'alert' : 'status'}>
      {children}
    </p>
  )
}
export function SkipLink() {
  return (
    <a className="skip" href="#content">
      Skip to content
    </a>
  )
}
