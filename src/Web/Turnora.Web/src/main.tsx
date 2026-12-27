import { StrictMode } from 'react'
import { createRoot } from 'react-dom/client'
import { LandingPage } from './pages/LandingPage'
import { CatalogPage } from './pages/CatalogPage'
import './styles.css'
import './motion.css'

createRoot(document.getElementById('root')!).render(
  <StrictMode>{window.location.pathname.replace(/\/$/, '') === '/catalog' ? <CatalogPage /> : <LandingPage />}</StrictMode>,
)
