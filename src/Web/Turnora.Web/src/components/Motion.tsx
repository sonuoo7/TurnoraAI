import { useEffect, useRef, type ReactNode } from 'react'

export function Reveal({ children }: { children: ReactNode }) {
  const container = useRef<HTMLDivElement>(null)
  useEffect(() => {
    const el = container.current
    if (!el || !('IntersectionObserver' in window)) return
    const observer = new IntersectionObserver(([entry]) => {
      if (entry.isIntersecting) {
        el.classList.add('revealed')
        observer.disconnect()
      }
    })
    observer.observe(el)
    return () => observer.disconnect()
  }, [])
  return <div ref={container}>{children}</div>
}

export function AnimatedNumber({ value }: { value: number }) {
  const output = useRef<HTMLElement>(null)
  useEffect(() => {
    const el = output.current
    if (!el) return
    const preference = matchMedia('(prefers-reduced-motion: reduce)')
    let frame = 0
    const finish = () => {
      cancelAnimationFrame(frame)
      el.textContent = String(value)
    }
    if (!preference.matches && value > 0) {
      const start = performance.now()
      const draw = (now: number) => {
        const progress = Math.min(1, Math.max(0, (now - start) / 340))
        el.textContent = String(Math.round(value * (1 - (1 - progress) ** 3)))
        if (progress < 1) frame = requestAnimationFrame(draw)
      }
      frame = requestAnimationFrame(draw)
    }
    preference.addEventListener('change', finish)
    return () => {
      finish()
      preference.removeEventListener('change', finish)
    }
  }, [value])
  return <><b className="sr-only">{value}</b><b aria-hidden="true" ref={output}>{value}</b></>
}

export function PendingIcon() {
  return <i className="pending-icon" aria-hidden="true" />
}
