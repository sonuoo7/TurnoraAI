import { HubConnectionBuilder, HttpTransportType, LogLevel } from '@microsoft/signalr'
import { useEffect, useState } from 'react'
import type { CatalogSession } from '../services/catalogSession'

type Link = 'Connecting' | 'Live' | 'Reconnecting' | 'Polling'

export function useFlow(session: CatalogSession, refresh: () => Promise<void>, enabled = true) {
  const [state, setState] = useState<Link>('Connecting')
  useEffect(() => {
    if (!enabled) return
    let disposed = false
    let retry: number | undefined
    let batch: number | undefined
    function invalidate() {
      if (disposed || document.hidden || batch !== undefined) return
      batch = window.setTimeout(() => {
        batch = undefined
        void refresh()
      }, 100)
    }
    const hub = new HubConnectionBuilder()
      .withUrl('/hubs/v1/flow', {
        accessTokenFactory: () => session.flowToken(),
        transport: HttpTransportType.WebSockets,
        withCredentials: false,
      })
      .configureLogging(LogLevel.None)
      .withAutomaticReconnect([0, 1500, 4000, 8000])
      .build()
    function connected() {
      if (disposed) return
      setState('Live')
      invalidate()
      if (!document.hidden) session.visitUpdates.dispatchEvent(new Event('change'))
    }
    function backoff() {
      if (disposed || retry !== undefined) return
      setState('Polling')
      retry = window.setTimeout(start, 10000)
    }
    function start() {
      retry = undefined
      if (!disposed) void hub.start().then(connected, backoff)
    }
    for (const name of ['flowChanged', 'queueChanged']) hub.on(name, invalidate)
    hub.on('visitChanged', () => {
      invalidate()
      if (!disposed && !document.hidden) session.visitUpdates.dispatchEvent(new Event('change'))
    })
    hub.onreconnecting(() => { if (!disposed) setState('Reconnecting') })
    hub.onreconnected(connected)
    hub.onclose(backoff)
    start()
    return () => {
      disposed = true
      window.clearTimeout(batch)
      window.clearTimeout(retry)
      void hub.stop()
    }
  }, [enabled, refresh, session])
  return state
}

export function LiveBadge({ state }: { state: Link }) {
  return <span className={'flow-link link-' + state} role="status" title="Queue status also refreshes every 15 seconds">
    {state === 'Polling' ? 'Live offline · polling' : state}
  </span>
}
